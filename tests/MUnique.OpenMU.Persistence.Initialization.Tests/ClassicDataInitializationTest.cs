// <copyright file="ClassicDataInitializationTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;
using MUnique.OpenMU.GameLogic.PlugIns.UnlockCharacterClass;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the classic (Season 1 content with DK, DW and Elf) data initialization for the Season 6 client.
/// </summary>
[TestFixture]
internal class ClassicDataInitializationTest
{
    private GameConfiguration _gameConfiguration = null!;
    private IContext _context = null!;
    private InMemoryPersistenceContextProvider _contextProvider = null!;

    /// <summary>
    /// Creates the classic data once for all tests.
    /// </summary>
    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        JsonConverterRegistry.ClearConverters();
        JsonConverterRegistry.RegisterConverter(new MUnique.OpenMU.Interfaces.LocalizedStringJsonConverter()); // As at the start of the server, it's needed for the messages.
        this._contextProvider = new InMemoryPersistenceContextProvider();
        var dataInitialization = new ClassicDataInitialization(this._contextProvider, new NullLoggerFactory());
        await dataInitialization.CreateInitialDataAsync(2, true).ConfigureAwait(false);
        this._context = this._contextProvider.CreateNewContext();
        this._gameConfiguration = (await this._context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
    }

    /// <summary>
    /// Checks the fresh classic arrow costs and repeats the repair on legacy ammunition.
    /// </summary>
    [Test]
    public async Task OnlyInfinityArrowAddsManaCostAsync()
    {
        var arrows = this._gameConfiguration.Items.Single(i => i.Group == 4 && i.Number == 15);
        var cost = arrows.BasePowerUpAttributes.Single(p => p.TargetAttribute == Stats.SkillExtraManaCost);
        var effect = this._gameConfiguration.MagicEffects.Single(e => e.Number == (byte)Skills.MagicEffectNumber.InfiniteArrow);
        var surcharge = effect.PowerUpDefinitions.Single(p => p.TargetAttribute == Stats.SkillExtraManaCost);
        Assert.That(cost.BonusPerLevelTable, Is.Null);
        Assert.That(surcharge.Boost!.ConstantValue.Value, Is.EqualTo(10));

        cost.BonusPerLevelTable = this._gameConfiguration.ItemLevelBonusTables.Single(t => t.Name.ValueInNeutralLanguage == "Mana Loss After Hit (Bolts/Arrows)");
        effect.PowerUpDefinitions.Remove(surcharge);
        var update = new ClassicArrowManaCostUpdatePlugIn();
        for (var run = 0; run < 2; run++)
        {
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            Assert.That(cost.BonusPerLevelTable, Is.Null);
            Assert.That(effect.PowerUpDefinitions.Single(p => p.TargetAttribute == Stats.SkillExtraManaCost).Boost!.ConstantValue.Value, Is.EqualTo(10));
        }
    }

    /// <summary>
    /// Checks the fresh monster assignments and repairs an existing classic configuration twice.
    /// </summary>
    [Test]
    public async Task AtlansMonstersUseNormalAttacksAsync()
    {
        var lizard = this._gameConfiguration.Monsters.Single(m => m.Number == 48);
        var valkyrie = this._gameConfiguration.Monsters.Single(m => m.Number == 52);
        Assert.That(lizard.AttackSkill, Is.Null);
        Assert.That(valkyrie.AttackSkill, Is.Null);
        var others = this._gameConfiguration.Monsters.Where(m => m.Number is not (48 or 52)).ToList();
        var otherSkills = others.Select(m => m.AttackSkill).ToList();
        lizard.AttackSkill = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.Lightning);
        valkyrie.AttackSkill = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.Ice);
        var update = new ClassicAtlansAttacksUpdatePlugIn();
        for (var run = 0; run < 2; run++)
        {
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            Assert.That(lizard.AttackSkill, Is.Null);
            Assert.That(valkyrie.AttackSkill, Is.Null);
            Assert.That(others.Select(m => m.AttackSkill), Is.EqualTo(otherSkills));
        }
    }

    /// <summary>
    /// Disposes the context.
    /// </summary>
    [OneTimeTearDown]
    public void TearDown()
    {
        JsonConverterRegistry.ClearConverters();
        this._context.Dispose();
    }

    /// <summary>
    /// Tests that only Dark Wizard, Dark Knight, Fairy Elf and Magic Gladiator can be created, and only they and their second classes are active.
    /// </summary>
    [Test]
    public void OnlyClassicClassesAreActive()
    {
        var active = this._gameConfiguration.CharacterClasses.Where(c => c.IsActive).Select(c => (int)c.Number).Order();
        var creatable = this._gameConfiguration.CharacterClasses.Where(c => c.CanGetCreated).Select(c => (int)c.Number).Order();

        Assert.That(active, Is.EqualTo(new[] { 0, 2, 4, 6, 8, 10, 12 }));
        Assert.That(creatable, Is.EqualTo(new[] { 0, 4, 8, 12 }));
    }

    /// <summary>
    /// Tests that every account can create a Magic Gladiator from the start, by the active <see cref="UnlockedCharacterClassesPlugIn"/>.
    /// </summary>
    [Test]
    public void MagicGladiatorIsUnlockedForEveryAccount()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(p => p.TypeId == typeof(UnlockedCharacterClassesPlugIn).GUID);

        Assert.That(plugIn.IsActive, Is.True);
        Assert.That(plugIn.GetConfiguration<UnlockedCharacterClassesConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())?.ClassNumbers, Is.EquivalentTo(new byte[] { 12 }));
    }

    /// <summary>
    /// Tests that the update activates the Magic Gladiator, its items and the <see cref="UnlockedCharacterClassesPlugIn"/>
    /// in an existing classic database where it's inactive, without activating non-classic items.
    /// </summary>
    [Test]
    public async Task UpdateActivatesMagicGladiatorAsync()
    {
        var magicGladiator = this._gameConfiguration.CharacterClasses.Single(c => c.Number == 12);
        var magicGladiatorItems = this._gameConfiguration.Items
            .Where(i => i.IsActive && i.QualifiedCharacters.Count > 0 && i.QualifiedCharacters.All(c => c.Number == 12))
            .ToList();
        var activeItems = this._gameConfiguration.Items.Count(i => i.IsActive);
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(p => p.TypeId == typeof(UnlockedCharacterClassesPlugIn).GUID);
        magicGladiator.IsActive = false;
        magicGladiator.CanGetCreated = false;
        magicGladiatorItems.ForEach(i => i.IsActive = false);
        plugIn.IsActive = false;

        await new ClassicMagicGladiatorUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(magicGladiator.IsActive, Is.True);
        Assert.That(magicGladiator.CanGetCreated, Is.True);
        Assert.That(magicGladiatorItems.Select(i => i.IsActive), Is.All.True);
        Assert.That(this._gameConfiguration.Items.Count(i => i.IsActive), Is.EqualTo(activeItems));
        Assert.That(plugIn.IsActive, Is.True);
    }

    /// <summary>
    /// Tests that no content newer than Season 1 is active, except the bosses which the classic server spawns additionally,
    /// the monsters of Aida 2, the suppliers of the Castle Siege, the Magic Backpack, which the medal merchant sells, and the Duel Arena.
    /// </summary>
    [Test]
    public void NoNewerContentIsActive()
    {
        var target = ClassicContentRestriction.TargetVersion;
        Assert.That(this._gameConfiguration.Maps.Where(m => m.IsActive && m.IntroducedIn > target && m.Number != 64), Is.Empty);
        var addedMonsters = ClassicBosses.Bosses.Where(b => b.Spawn is not null).Select(b => b.MonsterNumber).Concat(ClassicCastleSiege.SupplierNumbers).Concat(ClassicAida2.Monsters.Keys).ToHashSet();
        Assert.That(this._gameConfiguration.Monsters.Where(m => m.IsActive && m.IntroducedIn > target && !addedMonsters.Contains(m.Number)), Is.Empty);
        Assert.That(this._gameConfiguration.Items.Where(m => m.IsActive && m.IntroducedIn > target && !(m.Group == 14 && m.Number == 162) && !ClassicMagicGladiatorSkills.IsMagicGladiatorSkillItem(m) && !ClassicElfSkills.IsElfSkillItem(m)), Is.Empty);
        Assert.That(this._gameConfiguration.MiniGameDefinitions.Where(m => m.IsActive && m.IntroducedIn > target), Is.Empty);
        Assert.That(this._gameConfiguration.Maps.Single(m => m.Number == 0).IsActive, Is.True, "Lorencia");
        Assert.That(this._gameConfiguration.Maps.Single(m => m.Number == 10).IsActive, Is.True, "Icarus");
    }

    /// <summary>
    /// Tests that the warp list offers no warps to removed or newer maps (Crywolf, Kanturu, Elvenland, Karutan, ...),
    /// while it still offers the classic ones.
    /// </summary>
    [Test]
    public void WarpListOffersOnlyActiveMaps()
    {
        var warps = MUnique.OpenMU.GameLogic.PlugIns.ShowWarpListAfterEnterWorldPlugIn.GetSelectableWarps(this._gameConfiguration.WarpList);
        var warpIndexes = warps.Select(w => (int)w.Index).ToList();

        Assert.That(this._gameConfiguration.Maps.Single(m => m.Number == 33).IsActive, Is.True, "Aida");
        Assert.That(this._gameConfiguration.Maps.Single(m => m.Number == 34).IsActive, Is.False, "Crywolf Fortress");
        Assert.That(warps.Select(w => w.Gate!.Map!).Where(m => !m.IsActive), Is.Empty);
        Assert.That(warpIndexes, Does.Contain(2).And.Contain(23).And.Contain(25).And.Contain(27), "Lorencia, Icarus, Aida and Aida 2");
        Assert.That(warpIndexes, Has.None.AnyOf(26, 28, 29, 30, 31, 32, 33, 34, 42, 43, 45, 46, 47, 48));
    }

    /// <summary>
    /// Tests that no active map drops the materials of the Fenrir, because the classic server doesn't offer it.
    /// </summary>
    [Test]
    public void FenrirMaterialsDropNowhere()
    {
        bool IsMaterial(ItemDefinition item) => item.Group == 13 && item.Number is >= 32 and <= 37;

        var dropMaps = this._gameConfiguration.Maps.Where(m => m.DropItemGroups.Any(g => g.PossibleItems.Any(IsMaterial))).ToList();
        Assert.That(dropMaps.Select(m => m.Number), Is.EqualTo(new[] { 34 }));
        Assert.That(dropMaps.Where(m => m.IsActive), Is.Empty);
        Assert.That(this._gameConfiguration.Monsters.Where(m => m.DropItemGroups.Any(g => g.PossibleItems.Any(IsMaterial))), Is.Empty);
        Assert.That(this._gameConfiguration.Items.SelectMany(i => i.DropItems).Where(g => g.PossibleItems.Any(IsMaterial)), Is.Empty);
        Assert.That(this._gameConfiguration.Monsters.Where(m => m.MerchantStore?.Items.Any(i => i.Definition is { } item && IsMaterial(item)) is true), Is.Empty);
    }

    /// <summary>
    /// Tests that the update closes the Crywolf Fortress of an existing classic database, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateRemovesCrywolfAsync()
    {
        var crywolf = this._gameConfiguration.Maps.Single(m => m.Number == 34);
        var loren = this._gameConfiguration.Maps.Single(m => m.Number == 30);
        Assert.That(loren.EnterGates.Any(g => g.TargetGate?.Map == crywolf), Is.True, "The way from the Valley of Loren.");
        crywolf.IsActive = true;

        var update = new ClassicRemovedMapsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(update.Version, Is.EqualTo(2));
        Assert.That(crywolf.IsActive, Is.False);
        Assert.That(loren.IsActive, Is.True, "The Valley of Loren is needed for the Castle Siege.");
    }

    /// <summary>
    /// Tests that items which only inactive classes can wear, and non-classic items of an unknown version, are inactive,
    /// while the classic items stay active.
    /// </summary>
    [Test]
    public void NonClassicItemsAreInactive()
    {
        bool IsActive(byte group, short number) => this._gameConfiguration.Items.Single(i => i.Group == group && i.Number == number).IsActive;

        Assert.That(IsActive(0, 0), Is.True, "Kris");
        Assert.That(IsActive(13, 21), Is.True, "Ring of Fire");
        Assert.That(IsActive(13, 47), Is.True, "Blood Castle Ticket");
        Assert.That(IsActive(14, 13), Is.True, "Jewel of Bless");
        Assert.That(IsActive(2, 8), Is.False, "Battle Scepter (Dark Lord)");
        Assert.That(IsActive(8, 66), Is.False, "Adamantine Armor");
        Assert.That(IsActive(14, 72), Is.False, "Scroll of Quickness");
        Assert.That(IsActive(14, 42), Is.False, "Jewel of Harmony");
        Assert.That(this._gameConfiguration.Monsters.Single(m => m.Number == 78).IsActive, Is.True, "Golden Goblin");
    }

    /// <summary>
    /// Tests that items can't be upgraded above +13.
    /// </summary>
    [Test]
    public void ItemsAreLimitedToLevel13()
    {
        Assert.That(this._gameConfiguration.Items.Max(i => i.MaximumItemLevel), Is.LessThanOrEqualTo(ClassicContentRestriction.MaximumItemLevel));
        var goblinCraftings = this._gameConfiguration.Monsters.Single(m => m.Number == 238).ItemCraftings;
        Assert.That(goblinCraftings.Select(c => (int)c.Number), Does.Contain(23).And.Not.Contain(49).And.Not.Contain(50));
    }

    /// <summary>
    /// Tests that skills and the scrolls and orbs which teach them have no level requirement, while other requirements stay.
    /// </summary>
    [Test]
    public void SkillsHaveNoLevelRequirement()
    {
        static bool IsLevel(AttributeRequirement r) => r.Attribute?.Id == GameLogic.Attributes.Stats.Level.Id;

        Assert.That(this._gameConfiguration.Skills.Where(s => s.Requirements.Any(IsLevel)).Select(s => s.Number), Is.Empty);
        var learningItems = this._gameConfiguration.Items.Where(i => i.Skill is not null && i.Group is 12 or 15).ToList();
        Assert.That(learningItems, Is.Not.Empty);
        Assert.That(learningItems.Where(i => i.Requirements.Any(IsLevel)).Select(i => (i.Group, i.Number)), Is.Empty);
        var scrollOfPoison = this._gameConfiguration.Items.Single(i => i.Group == 15 && i.Number == 0);
        Assert.That(scrollOfPoison.Requirements, Is.Not.Empty, "the energy requirement stays");
    }

    /// <summary>
    /// Tests that the update removes the skill level requirements from an existing classic database.
    /// </summary>
    [Test]
    public async Task UpdateRemovesSkillLevelRequirementsAsync()
    {
        var level = this._gameConfiguration.Attributes.First(a => a.Id == GameLogic.Attributes.Stats.Level.Id);
        var skill = this._gameConfiguration.Skills.First(s => s.Number == 41); // Twisting Slash
        var requirement = this._context.CreateNew<AttributeRequirement>();
        requirement.Attribute = level;
        requirement.MinimumValue = 80;
        skill.Requirements.Add(requirement);

        await new ClassicSkillLevelRequirementsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(skill.Requirements.Any(r => r.Attribute?.Id == level.Id), Is.False);
    }

    /// <summary>
    /// Checks the client energy thresholds on fresh data and after upgrading the old skill table.
    /// </summary>
    [Test]
    public async Task SummonEnergyMatchesOrbLevelsAsync()
    {
        var energy = this._gameConfiguration.Skills.Where(s => s.Number is >= 30 and <= 36)
            .OrderBy(s => s.Number)
            .Select(s => s.Requirements.Single(r => r.Attribute?.Id == Stats.TotalEnergy.Id)).ToList();
        int[] expected = [30, 60, 90, 130, 170, 210, 300];
        Assert.That(energy.Select(r => r.MinimumValue), Is.EqualTo(expected));
        energy[3].MinimumValue = 230;
        var update = new ClassicSkillLevelRequirementsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(energy.Select(r => r.MinimumValue), Is.EqualTo(expected));
    }

    /// <summary>
    /// Tests that the buffs of Dark Wizard, Dark Knight and Fairy Elf can be cast on other players, as in the original game.
    /// </summary>
    /// <param name="skillNumber">The skill number.</param>
    /// <param name="restriction">The expected target restriction.</param>
    [TestCase(16, SkillTargetRestriction.Party)] // Soul Barrier
    [TestCase(27, SkillTargetRestriction.Player)] // Greater Defense
    [TestCase(28, SkillTargetRestriction.Player)] // Greater Damage
    [TestCase(48, SkillTargetRestriction.Undefined)] // Swell Life
    public void BuffsAffectOtherPlayers(short skillNumber, SkillTargetRestriction restriction)
    {
        var skill = this._gameConfiguration.Skills.Single(s => s.Number == skillNumber);

        Assert.That(skill.TargetRestriction, Is.EqualTo(restriction));
    }

    /// <summary>
    /// Tests that the update lets the self-only buffs of an earlier classic database affect other players again.
    /// </summary>
    [Test]
    public async Task UpdateRestoresBuffTargetsAsync()
    {
        var soulBarrier = this._gameConfiguration.Skills.Single(s => s.Number == 16);
        var greaterDamage = this._gameConfiguration.Skills.Single(s => s.Number == 28);
        var swellLife = this._gameConfiguration.Skills.Single(s => s.Number == 48);
        Assert.That(swellLife.Target, Is.EqualTo(SkillTarget.ImplicitParty));
        foreach (var skill in new[] { soulBarrier, greaterDamage, swellLife })
        {
            skill.TargetRestriction = SkillTargetRestriction.Self;
        }

        swellLife.Target = SkillTarget.ImplicitPlayer;

        await new ClassicPartyBuffsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(soulBarrier.TargetRestriction, Is.EqualTo(SkillTargetRestriction.Party));
        Assert.That(greaterDamage.TargetRestriction, Is.EqualTo(SkillTargetRestriction.Player));
        Assert.That(swellLife.TargetRestriction, Is.EqualTo(SkillTargetRestriction.Undefined));
        Assert.That(swellLife.Target, Is.EqualTo(SkillTarget.ImplicitParty));
    }

    /// <summary>
    /// Tests that no store sells the potion stacks of three pieces anymore, and that every store except the medal merchant
    /// sells stacks of 255 large healing and large mana potions, which don't overlap other items.
    /// </summary>
    [Test]
    public void AllStoresSellLargePotionStacks()
    {
        var stores = this._gameConfiguration.Monsters
            .Where(m => m.Number != MedalMerchantConfiguration.DefaultMerchantNumber)
            .Select(m => m.MerchantStore)
            .OfType<ItemStorage>()
            .ToList();

        Assert.That(stores, Is.Not.Empty);
        foreach (var store in stores)
        {
            Assert.That(store.Items.Where(i => i.Definition!.Group == 14 && (int)i.Durability == 3), Is.Empty);
            foreach (var potionNumber in new short[] { 3, 6 })
            {
                Assert.That(
                    store.Items.Count(i => i.Definition!.Group == 14 && i.Definition.Number == potionNumber && (int)i.Durability == ClassicMerchantStores.LargePotionStackSize),
                    Is.EqualTo(1));
            }

            static IEnumerable<int> Cells(Item item) => Enumerable.Range(0, item.Definition!.Height)
                .SelectMany(r => Enumerable.Range(0, item.Definition.Width).Select(c => item.ItemSlot + (r * 8) + c));
            var largeStacks = store.Items.Where(i => (int)i.Durability == ClassicMerchantStores.LargePotionStackSize).ToList();
            var otherCells = store.Items.Except(largeStacks).SelectMany(Cells).ToList();
            Assert.That(largeStacks.SelectMany(Cells), Is.Unique);
            Assert.That(largeStacks.SelectMany(Cells).Intersect(otherCells), Is.Empty);
        }
    }

    /// <summary>
    /// Tests that every active skill scroll and orb is sold by the store of its class, and only there:
    /// Dark Wizard at Pasi the Mage, Dark Knight and Magic Gladiator at Hanzo the Blacksmith and Fairy Elf at Elf Lala.
    /// A scroll of the Dark Wizard and the Magic Gladiator is only sold by Pasi the Mage.
    /// </summary>
    /// <param name="merchantNumber">The number of the merchant.</param>
    /// <param name="firstClassNumber">The number of the first class of the class family.</param>
    [TestCase(254, 0)]
    [TestCase(251, 4)]
    [TestCase(242, 8)]
    public void SkillStoreSellsAllSkillItemsOfItsClass(short merchantNumber, byte firstClassNumber)
    {
        var classes = Enumerable.Range(firstClassNumber, 4).Select(n => (byte)n).ToHashSet();
        if (merchantNumber == 251)
        {
            classes.Add(12); // Magic Gladiator
        }

        bool IsSkillItem(ItemDefinition? definition) => definition?.Skill is not null && definition.Group is 12 or 15;
        bool IsForClass(ItemDefinition definition) => definition.QualifiedCharacters.Any(c => classes.Contains(c.Number))
            && (merchantNumber == 254 || !definition.QualifiedCharacters.Any(c => c.Number is >= 0 and <= 3));

        var store = this._gameConfiguration.Monsters.Single(m => m.Number == merchantNumber).MerchantStore!;
        var expected = this._gameConfiguration.Items
            .Where(i => i.IsActive && IsSkillItem(i) && IsForClass(i))
            .SelectMany(i => Enumerable.Range(0, i.MaximumItemLevel + 1).Select(level => (i.Group, i.Number, level)))
            .ToList();
        var sold = store.Items
            .Where(i => IsSkillItem(i.Definition))
            .Select(i => (i.Definition!.Group, i.Definition.Number, level: (int)i.Level))
            .ToList();

        Assert.That(expected, Is.Not.Empty);
        Assert.That(sold, Is.EquivalentTo(expected));

        static IEnumerable<int> Cells(Item item) => Enumerable.Range(0, item.Definition!.Height)
            .SelectMany(r => Enumerable.Range(0, item.Definition.Width).Select(c => item.ItemSlot + (r * 8) + c));
        Assert.That(store.Items.SelectMany(Cells), Is.Unique);
        Assert.That(store.Items.SelectMany(Cells), Is.All.LessThan(120));
    }

    /// <summary>
    /// Tests that all skills of the second classes are offered: the scrolls of Decay, Ice Storm and Nova of the Soul Master
    /// are active and sold by Pasi the Mage, the orbs of Rageful Blow and Death Stab of the Blade Knight and the Orb of Fire Slash
    /// of the Magic Gladiator by Hanzo the Blacksmith, and the Orb of Ice Arrow of the Muse Elf by Elf Lala.
    /// </summary>
    [Test]
    public void SecondClassSkillsAreSold()
    {
        this.AssertSecondClassSkillsAreSold();
    }

    /// <summary>
    /// Tests that the second class skills update repairs a classic database from which the earlier update removed the
    /// scrolls of Decay, Ice Storm and Nova, which lacks the Orb of Fire Slash at Hanzo the Blacksmith and in which the
    /// quest item of the combo has the default drop chance, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task SecondClassSkillsUpdateIsRepeatableAsync()
    {
        await new ClassicRemovedSkillScrollsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var hanzo = this._gameConfiguration.Monsters.Single(m => m.Number == 251).MerchantStore!;
        foreach (var fireSlash in hanzo.Items.Where(i => i.Definition is { Group: 12, Number: 16 }).ToList())
        {
            hanzo.Items.Remove(fireSlash);
        }

        var comboQuestItem = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == GuidHelper.CreateGuid<DropItemGroup>(3, 24, 6));
        comboQuestItem.Chance = 10.0 / 10000.0;
        Assume.That(this._gameConfiguration.Items.Single(i => i is { Group: 15, Number: 16 }).IsActive, Is.False);

        var update = new ClassicSecondClassSkillsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertSecondClassSkillsAreSold();
        Assert.That(comboQuestItem.Chance, Is.EqualTo(ClassicRates.QuestItemDropChance));
        Assert.That(update.DependsOn.Select(d => d.Key), Does.Contain(typeof(ClassicRemovedSkillScrollsUpdatePlugIn).GUID));
    }

    /// <summary>
    /// Tests that Marlon, who gives the quests of the second classes and the combo of the Blade Knight,
    /// stands in Devias on a free, walkable safezone tile and doesn't wander.
    /// </summary>
    [Test]
    public void MarlonStandsInDevias()
    {
        var marlon = this._gameConfiguration.Monsters.Single(m => m.Number == 229);
        var devias = this._gameConfiguration.Maps.Single(m => m.Number == 2 && m.Discriminator == 0);
        var spawn = devias.MonsterSpawns.Single(s => s.MonsterDefinition == marlon);
        var terrain = new GameMapTerrain(devias);

        Assert.That(marlon.IsActive, Is.True);
        Assert.That(marlon.Quests.Select(q => q.Number), Is.SupersetOf(new short[] { 2, 3 }));
        Assert.That((spawn.X1, spawn.Y1, spawn.X2, spawn.Y2, spawn.Quantity, spawn.SpawnTrigger), Is.EqualTo(((byte)197, (byte)48, (byte)197, (byte)48, (short)1, SpawnTrigger.Automatic)));
        Assert.That(terrain.WalkMap[197, 48] && terrain.SafezoneMap[197, 48], Is.True);
        Assert.That(devias.MonsterSpawns.Where(s => s != spawn && s.MonsterDefinition?.IsActive is true).Any(s => s.X1 == 197 && s.Y1 == 48), Is.False);
        Assert.That(this._gameConfiguration.Maps.Where(m => m != devias).SelectMany(m => m.MonsterSpawns).Any(s => s.MonsterDefinition == marlon), Is.False);
    }

    /// <summary>
    /// Tests that nothing of the Dark Lord drops or can be created: no Crest of Monarch in Icarus, no Spirit, no Pet Trainer.
    /// </summary>
    [Test]
    public void DarkLordLeftoversAreRemoved()
    {
        this.AssertDarkLordLeftoversAreRemoved();
    }

    /// <summary>
    /// Tests that the update removes the leftovers of the Dark Lord from an existing classic database, in which the
    /// Season 6 update added the drop group of the Crest of Monarch to Icarus, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task UpdateRemovesDarkLordLeftoversAsync()
    {
        await new AddCrestOfMonarchDropGroupUpdateSeason6().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var spirit = this._gameConfiguration.Items.Single(i => i is { Group: 13, Number: 31 });
        spirit.IsActive = true;
        this._gameConfiguration.Monsters.Single(m => m.Number == 226).IsActive = true;
        var spiritDrop = this._context.CreateNew<DropItemGroup>();
        spiritDrop.Chance = 0.001;
        spiritDrop.PossibleItems.Add(spirit);
        this._gameConfiguration.DropItemGroups.Add(spiritDrop);
        this._gameConfiguration.Maps.First(m => m.Number == 0).DropItemGroups.Add(spiritDrop);
        Assume.That(this._gameConfiguration.Maps.Single(m => m.Number == 10 && m.Discriminator == 0).DropItemGroups.Select(g => g.GetId()), Does.Contain(ClassicDarkLordLeftovers.CrestOfMonarchDropGroupId));

        var update = new ClassicDarkLordLeftoversUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertDarkLordLeftoversAreRemoved();
        Assert.That(update.DependsOn.Select(d => d.Key), Does.Contain(typeof(AddCrestOfMonarchDropGroupUpdateSeason6).GUID));
    }

    /// <summary>
    /// Tests that the earlier update deactivates the scrolls of Decay, Ice Storm and Nova of an existing classic database
    /// and removes them from the store of Pasi the Mage. The second class skills update brings them back afterwards.
    /// </summary>
    [Test]
    public async Task UpdateRemovesDecayIceStormAndNovaScrollsAsync()
    {
        var scrolls = this._gameConfiguration.Items.Where(i => i.Group == 15 && i.Number is 16 or 17 or 18).ToList();
        var pasi = this._gameConfiguration.Monsters.Single(m => m.Number == 254).MerchantStore!;
        scrolls.ForEach(i => i.IsActive = true);
        await ClassicMerchantStores.ApplyAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assume.That(pasi.Items.Where(i => scrolls.Contains(i.Definition!)), Is.Not.Empty);

        var update = new ClassicRemovedSkillScrollsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(scrolls.Select(i => i.IsActive), Is.All.False);
        Assert.That(pasi.Items.Where(i => scrolls.Contains(i.Definition!)), Is.Empty);

        await new ClassicSecondClassSkillsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertSecondClassSkillsAreSold();
    }

    /// <summary>
    /// Tests that the update replaces the potion stacks of three pieces of an existing classic database,
    /// and that applying it again doesn't add the large potion stacks twice.
    /// </summary>
    [Test]
    public async Task UpdateReplacesThreePieceStacksAsync()
    {
        var store = this._gameConfiguration.Monsters.First(m => m.MerchantStore is not null).MerchantStore!;
        var largeHealing = this._gameConfiguration.Items.Single(i => i.Group == 14 && i.Number == 3);
        foreach (var large in store.Items.Where(i => i.Definition == largeHealing).ToList())
        {
            store.Items.Remove(large);
        }

        var stack = this._context.CreateNew<Item>();
        stack.Definition = largeHealing;
        stack.Durability = 3;
        stack.ItemSlot = 119;
        store.Items.Add(stack);

        var update = new ClassicLargePotionStacksUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(store.Items, Does.Not.Contain(stack));
        Assert.That(store.Items.Count(i => i.Definition == largeHealing && (int)i.Durability == 255), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that the new database has the Season 6 updates installed, because the classic data is built on the
    /// Season 6 data and the update service treats it as a Season 6 database by its client version.
    /// Otherwise, the next start would apply them all again and e.g. reactivate the Chaos Castle.
    /// </summary>
    [Test]
    public async Task NoMandatoryUpdateIsPendingAsync()
    {
        var plugInManager = new PlugInManager(null, new NullLoggerFactory(), null, null);
        plugInManager.DiscoverAndRegisterPlugIns(typeof(DataUpdateService).Assembly);
        var updateService = new DataUpdateService(this._contextProvider, plugInManager);

        var installed = await updateService.GetInstalledUpdatesAsync().ConfigureAwait(false);
        var pending = await updateService.DetermineMandatoryUpdatesAsync().ConfigureAwait(false);

        Assert.That(installed, Is.Not.Empty);
        Assert.That(pending.Select(update => update.Name), Is.Empty);
    }

    /// <summary>
    /// Tests that the test accounts only have characters of the classic classes (Dark Wizard, Dark Knight, Fairy Elf and Magic Gladiator,
    /// with their second classes), and none of the classes which the classic server doesn't have, like the Dark Lord,
    /// the Summoner, the Rage Fighter or the master classes. A master class character would
    /// open the master skill tree in the client.
    /// </summary>
    [Test]
    public async Task TestAccountsHaveOnlyClassicCharactersAsync()
    {
        int[] classicClasses = [0, 2, 4, 6, 8, 10, 12];
        var characters = (await this._context.GetAsync<Account>().ConfigureAwait(false)).SelectMany(a => a.Characters).ToList();

        Assert.That(characters, Is.Not.Empty);
        Assert.That(characters.Select(c => (int)c.CharacterClass!.Number).Distinct(), Is.SubsetOf(classicClasses));
        Assert.That(characters.Where(c => c.CharacterClass!.IsMasterClass).Select(c => c.Name), Is.Empty);
    }

    /// <summary>
    /// Tests that the reset feature and the experience rate by resets are active and configured.
    /// </summary>
    [Test]
    public void ResetPlugInsAreActiveAndConfigured()
    {
        var reset = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetFeaturePlugIn).GUID);
        var experience = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetExperienceRatePlugIn).GUID);
        Assert.That(reset.IsActive, Is.True);
        Assert.That(experience.IsActive, Is.True);
        Assert.That(reset.CustomConfiguration?.Replace(" ", string.Empty), Does.Contain("\"RequiredLevelIncreasePerReset\":10").And.Contain("\"ResetLimit\":55"));
        Assert.That(experience.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())?.GetMultiplier(0), Is.EqualTo(3));
    }

    /// <summary>
    /// Tests that the update raises the experience of the characters below 15 resets, that it keeps the multipliers from 15 resets on,
    /// which were changed by hand, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task FirstResetsExperienceUpdateKeepsLaterTiersAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetExperienceRatePlugIn).GUID);
        var original = plugIn.CustomConfiguration;
        try
        {
            var before = new MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration();
            foreach (var (resets, multiplier) in new[] { (0, 1f), (5, 0.8f), (10, 0.6f), (15, 0.55f), (20, 0.4f), (50, 0.25f) })
            {
                before.Tiers.Add(new() { MinimumResetCount = resets, Multiplier = multiplier });
            }

            plugIn.SetConfiguration(before, referenceHandler);
            var update = new ClassicFirstResetsExperienceUpdatePlugIn();
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

                var after = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(referenceHandler)!;
                Assert.That(
                    after.Tiers.Select(t => (t.MinimumResetCount, t.Multiplier)),
                    Is.EqualTo(new[] { (0, 3f), (5, 1.6f), (10, 0.9f), (15, 0.55f), (20, 0.4f), (50, 0.25f) }));
                for (var resets = 0; resets <= 55; resets++)
                {
                    var expected = before.GetMultiplier(resets) * (resets < 5 ? 3 : resets < 10 ? 2 : resets < 15 ? 1.5f : 1);
                    Assert.That(after.GetMultiplier(resets), Is.EqualTo(expected).Within(0.001f), $"{resets} resets");
                }
            }
        }
        finally
        {
            plugIn.CustomConfiguration = original;
        }
    }

    /// <summary>
    /// Tests that the update to 25 resets raises the experience from 15 to 24 resets by half, that the update to 15 resets brings back
    /// exactly the settings of a new database, that the multipliers never increase with the resets, and that applying one again changes nothing.
    /// </summary>
    [Test]
    public async Task ExperienceUntil25AndBackTo15ResetsUpdateAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetExperienceRatePlugIn).GUID);
        var original = plugIn.CustomConfiguration;
        var before = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(referenceHandler)!;
        try
        {
            foreach (var (update, factor) in new (UpdatePlugInBase, float)[] { (new ClassicExperienceUntil25ResetsUpdatePlugIn(), 1.5f), (new ClassicExperienceUntil15ResetsUpdatePlugIn(), 1) })
            {
                for (var run = 0; run < 2; run++)
                {
                    await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

                    var after = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(referenceHandler)!;
                    for (var resets = 0; resets <= 55; resets++)
                    {
                        Assert.That(after.GetMultiplier(resets), Is.EqualTo(before.GetMultiplier(resets) * (resets is >= 15 and < 25 ? factor : 1)).Within(0.001f), $"{resets} resets");
                        Assert.That(after.GetMultiplier(resets + 1), Is.LessThanOrEqualTo(after.GetMultiplier(resets)), $"{resets} resets");
                    }
                }
            }

            Assert.That(JsonNode.DeepEquals(JsonNode.Parse(plugIn.CustomConfiguration!), JsonNode.Parse(original!)), Is.True, plugIn.CustomConfiguration);
        }
        finally
        {
            plugIn.CustomConfiguration = original;
        }
    }

    /// <summary>
    /// Tests that the update to 15 resets keeps the multipliers which were changed by hand.
    /// </summary>
    [Test]
    public async Task ExperienceUntil15ResetsUpdateKeepsOwnMultipliersAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetExperienceRatePlugIn).GUID);
        var original = plugIn.CustomConfiguration;
        try
        {
            var before = new MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration();
            foreach (var (resets, multiplier) in new[] { (0, 2f), (15, 0.7f), (20, 0.6f), (25, 0.3f) })
            {
                before.Tiers.Add(new() { MinimumResetCount = resets, Multiplier = multiplier });
            }

            plugIn.SetConfiguration(before, referenceHandler);
            await new ClassicExperienceUntil15ResetsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

            var after = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(referenceHandler)!;
            Assert.That(after.Tiers.Select(t => (t.MinimumResetCount, t.Multiplier)), Is.EqualTo(new[] { (0, 2f), (15, 0.7f), (20, 0.4f), (25, 0.3f) }));
        }
        finally
        {
            plugIn.CustomConfiguration = original;
        }
    }

    /// <summary>
    /// Tests that the update limits the monsters of the Devil Square to 100, keeps everything else of the event,
    /// also a smaller factor which was set by hand, doesn't touch the Blood Castle, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task DevilSquareMonsterLimitUpdateAsync()
    {
        var devilSquare = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartPlugIn).GUID);
        var bloodCastle = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartPlugIn).GUID);
        var (original, originalBloodCastle) = (devilSquare.CustomConfiguration!, bloodCastle.CustomConfiguration);
        JsonArray Scalings(JsonNode configuration) => configuration["PartySizeScalings"]!["$values"]!.AsArray();
        try
        {
            var before = JsonNode.Parse(original)!;
            foreach (var (index, factor) in new[] { 0.5, 0.8, 1.0, 1.15, 1.3 }.Select((factor, index) => (index, factor)))
            {
                Scalings(before)[index]!["MonsterCountFactor"] = factor;
            }

            devilSquare.CustomConfiguration = before.ToJsonString();
            for (var run = 0; run < 2; run++)
            {
                await new ClassicDevilSquareMonsterLimitUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

                var after = JsonNode.Parse(devilSquare.CustomConfiguration!)!;
                Assert.That(Scalings(after).Select(s => s!["MonsterCountFactor"]!.GetValue<double>()), Is.EqualTo(new[] { 0.5, 0.8, 1.0, 1.0, 1.0 }));
                foreach (var (index, factor) in new[] { 0.5, 0.8, 1.0, 1.15, 1.3 }.Select((factor, index) => (index, factor)))
                {
                    Scalings(after)[index]!["MonsterCountFactor"] = factor;
                }

                Assert.That(JsonNode.DeepEquals(after, before), Is.True, "the other settings");
                Assert.That(bloodCastle.CustomConfiguration, Is.EqualTo(originalBloodCastle));
            }

            var most = this._gameConfiguration.MiniGameDefinitions
                .Where(d => d.Type == MiniGameType.DevilSquare && d.GameLevel <= ClassicEvents.DevilSquareTierLevels.Count)
                .SelectMany(d => d.Entrance!.Map!.MonsterSpawns.Where(s => s.SpawnTrigger == SpawnTrigger.AutomaticDuringWave).GroupBy(s => (d.GameLevel, s.WaveNumber)))
                .Max(wave => wave.Sum(s => s.Quantity) * ClassicEvents.DevilSquareMaximumMonsterFactor);
            Assert.That(most, Is.EqualTo(100));
        }
        finally
        {
            devilSquare.CustomConfiguration = original;
        }
    }

    /// <summary>
    /// Tests that the command <c>/npc</c> is active and refers to the store of the Potion Girl Amy.
    /// </summary>
    [Test]
    public void NpcCommandOpensTheStoreOfAmy()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(NpcChatCommandPlugIn).GUID);
        var amy = this._gameConfiguration.Monsters.Single(m => m.Number == 253);

        Assert.That(plugIn.IsActive, Is.True);
        Assert.That(amy.MerchantStore?.Items, Is.Not.Empty);
        Assert.That(plugIn.CustomConfiguration, Does.Contain($"\"$ref\": \"{amy.GetId()}\""));
    }

    /// <summary>
    /// Tests that the update chooses the store for the command <c>/npc</c> on an existing classic database, keeps the other
    /// settings of the command, and doesn't replace a merchant which was chosen by hand.
    /// </summary>
    [Test]
    public async Task UpdateSetsMerchantOfNpcCommandAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(NpcChatCommandPlugIn).GUID);
        var original = plugIn.CustomConfiguration;
        try
        {
            plugIn.SetConfiguration(new NpcChatCommandPlugIn.NpcChatCommandConfiguration { MinimumVipLevel = 1 }, referenceHandler);
            Assert.That(plugIn.CustomConfiguration, Does.Not.Contain("$ref"));
            await new ClassicNpcCommandUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            Assert.That(plugIn.CustomConfiguration, Does.Contain(this._gameConfiguration.Monsters.Single(m => m.Number == 253).GetId().ToString()));
            Assert.That(plugIn.CustomConfiguration, Does.Contain("\"MinimumVipLevel\": 1"));

            var other = this._gameConfiguration.Monsters.Single(m => m.Number == 251);
            plugIn.SetConfiguration(new NpcChatCommandPlugIn.NpcChatCommandConfiguration { OpenMerchantNpc = other }, referenceHandler);
            var chosen = plugIn.CustomConfiguration;
            await new ClassicNpcCommandUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            Assert.That(plugIn.CustomConfiguration, Is.EqualTo(chosen));
        }
        finally
        {
            plugIn.CustomConfiguration = original;
        }
    }

    /// <summary>
    /// Tests that the cash shop is deactivated.
    /// </summary>
    [Test]
    public void CashShopIsDeactivated()
    {
        var cashShop = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.CashShop.CashShopFeaturePlugIn).GUID);
        Assert.That(cashShop.IsActive, Is.False);
    }

    /// <summary>
    /// Tests that the inventory extensions are locked at the start, so that they're unlocked by the Magic Backpack.
    /// </summary>
    [Test]
    public void StartingInventoryExtensionsAreInactive()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.StartingInventoryExtensionsPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.False);
    }

    /// <summary>
    /// Tests that the update deactivates the starting inventory extensions on an existing classic database
    /// in which version 1 activated them, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task UpdateDeactivatesStartingInventoryExtensionsAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.StartingInventoryExtensionsPlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).IsActive = true;

        var update = new ClassicStartingInventoryExtensionsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).IsActive, Is.False);
    }

    /// <summary>
    /// Tests that the item level limit is active with +11, while the upgrade mixes up to +13 stay, so the limit can be raised.
    /// </summary>
    [Test]
    public void ItemLevelLimitIsActiveWithLevel11()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.ItemLevelLimitPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        Assert.That(plugIn.CustomConfiguration?.Replace(" ", string.Empty), Does.Contain("\"MaximumItemLevel\":11"));
    }

    /// <summary>
    /// Tests that the update activates the item level limit on an existing classic database
    /// which doesn't have the plugin configuration yet, and that applying it again doesn't add a second one.
    /// </summary>
    [Test]
    public async Task UpdateActivatesItemLevelLimitAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.ItemLevelLimitPlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));

        var update = new ClassicItemLevelLimitUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        Assert.That(plugIn.IsActive, Is.True);
    }

    /// <summary>
    /// Tests that the boss and box announcements are active, with the Box of Kundun +4 and +5.
    /// </summary>
    [Test]
    public void BossAndBoxAnnouncementsAreActive()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.BossAndBoxAnnouncementsPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossAndBoxAnnouncementsConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(configuration?.Boxes.Select(b => b.ItemLevel), Is.EquivalentTo(new byte[] { 11, 12 }));
        Assert.That(configuration?.BossMonsterNumbers, Does.Contain((short)77));
    }

    /// <summary>
    /// Tests that the update activates the boss and box announcements on an existing classic database
    /// which doesn't have the plugin configuration yet, and that applying it again doesn't add a second one.
    /// </summary>
    [Test]
    public async Task UpdateActivatesBossAndBoxAnnouncementsAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.BossAndBoxAnnouncementsPlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));

        var update = new ClassicBossAndBoxAnnouncementsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        Assert.That(plugIn.IsActive, Is.True);
    }

    /// <summary>
    /// Tests that the update splits the item exchange of an existing classic database, which still has the configuration
    /// with only the high items, into the three tiers, sets the required items to 3 and keeps the chances of the options.
    /// </summary>
    [Test]
    public async Task UpdateSplitsItemExchangeIntoTiersAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        plugIn.CustomConfiguration = """
            { "RequiredItems": 2, "MinimumDropLevel": 44, "TwoOptionsChance": 30, "ThreeOptionsChance": 5, "LuckChance": 50, "MaximumOptionLevel": 3, "TargetItems": { "$id": "", "$values": [ "Dragon Armor" ] } }
            """;

        var update = new ClassicItemExchangeTiersUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(configuration.RequiredItems, Is.EqualTo(3));
        Assert.That(configuration.TwoOptionsChance, Is.EqualTo(30));
        Assert.That(configuration.Tiers.Select(tier => tier.BoxOfKundunLevel), Is.EqualTo(new[] { 0, 0, 0, 3, 4, 5 }));
        Assert.That(configuration.FindTier("Bronze Armor")?.Accepts(20), Is.True);
        Assert.That(configuration.FindTier("Bronze Armor")?.Accepts(44), Is.True);
        Assert.That(configuration.FindTier("Plate Armor")?.GetDropLevelText(), Is.EqualTo("26+"));
        Assert.That(configuration.FindTier("Dragon Armor")?.GetDropLevelText(), Is.EqualTo("44+"));
    }

    /// <summary>
    /// Tests that the update of an existing classic database, which has the closed tiers (e.g. 0-25 and 26-43),
    /// lets higher excellent items be given in for lower items, adds the Leather, Pad and Vine sets and keeps the chances of the options.
    /// </summary>
    [Test]
    public async Task UpdateLetsHigherItemsGiveLowerItemsAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var closed = new MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration { TwoOptionsChance = 30 };
        closed.Tiers.ElementAt(0).MaximumDropLevel = 25;
        closed.Tiers.ElementAt(0).TargetItems.Remove("Pad Armor");
        closed.Tiers.ElementAt(1).MaximumDropLevel = 43;
        plugIn.SetConfiguration(closed, referenceHandler);

        await new ClassicItemExchangeHigherItemsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(referenceHandler)!;
        Assert.That(configuration.TwoOptionsChance, Is.EqualTo(30));
        Assert.That(configuration.FindTier("Pad Armor")?.Accepts(60), Is.True);
        Assert.That(configuration.FindTier("Plate Armor")?.Accepts(60), Is.True);
        Assert.That(configuration.FindTier("Plate Armor")?.Accepts(25), Is.False);
        Assert.That(configuration.FindTier("Dragon Armor")?.Accepts(43), Is.False);
    }

    /// <summary>
    /// Tests that the update of an existing classic database adds the Kris to the low items once,
    /// and keeps the other items and the chances of the options.
    /// </summary>
    [Test]
    public async Task UpdateAddsKrisToItemExchangeAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var withoutKris = new MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration { TwoOptionsChance = 30 };
        withoutKris.Tiers.ElementAt(0).TargetItems.Remove("Kris");
        withoutKris.Tiers.ElementAt(0).TargetItems.Remove("Pad Armor");
        plugIn.SetConfiguration(withoutKris, referenceHandler);

        var update = new ClassicItemExchangeKrisUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(referenceHandler)!;
        Assert.That(configuration.TwoOptionsChance, Is.EqualTo(30));
        Assert.That(configuration.FindTier("Kris"), Is.SameAs(configuration.Tiers.ElementAt(0)));
        Assert.That(configuration.Tiers.SelectMany(t => t.TargetItems).Count(name => name == "Kris"), Is.EqualTo(1));
        Assert.That(configuration.FindTier("Pad Armor"), Is.Null);
    }

    /// <summary>
    /// Tests that the new classic data doesn't give the Dragon Shield in the item exchange, and that the update of an existing
    /// classic database removes it, and keeps the other items and the chances of the options.
    /// </summary>
    [Test]
    public async Task UpdateRemovesDragonShieldFromItemExchangeAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var initial = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(referenceHandler)!;
        Assert.That(initial.FindTier("Dragon Shield"), Is.Null);

        var withShield = new MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration { TwoOptionsChance = 30 };
        withShield.Tiers.ElementAt(2).TargetItems.Add("Dragon Shield");
        withShield.Tiers.ElementAt(0).TargetItems.Remove("Pad Armor");
        var expected = withShield.Tiers.Select(t => t.TargetItems.Where(name => name != "Dragon Shield").ToList()).ToList();
        plugIn.SetConfiguration(withShield, referenceHandler);

        var update = new ClassicItemExchangeDragonShieldUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(referenceHandler)!;
        Assert.That(configuration.TwoOptionsChance, Is.EqualTo(30));
        Assert.That(configuration.Tiers.Select(t => t.TargetItems), Is.EqualTo(expected));
        Assert.That(configuration.FindTier("Dragon Slayer Shield"), Is.Not.Null);
        Assert.That(configuration.FindTier("Dragon Armor"), Is.Not.Null);
    }

    /// <summary>
    /// Tests that the update of an existing classic database, which has only the tiers of drop levels, adds the items of the
    /// Boxes of Kundun once, and keeps the other tiers and the chances of the options.
    /// </summary>
    [Test]
    public async Task UpdateAddsBoxOfKundunItemsToItemExchangeAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        plugIn.CustomConfiguration = """
            { "RequiredItems": 3, "TwoOptionsChance": 30, "ThreeOptionsChance": 5, "LuckChance": 50, "MaximumOptionLevel": 3, "Tiers": { "$id": "", "$values": [
              { "$id": "", "MinimumDropLevel": 0, "MaximumDropLevel": 0, "TargetItems": { "$id": "", "$values": [ "Pad Armor" ] } },
              { "$id": "", "MinimumDropLevel": 44, "MaximumDropLevel": 0, "TargetItems": { "$id": "", "$values": [ "Dragon Armor", "Crystal Sword" ] } } ] } }
            """;

        var update = new ClassicItemExchangeKundunUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(configuration.TwoOptionsChance, Is.EqualTo(30));
        Assert.That(configuration.Tiers.Select(tier => tier.BoxOfKundunLevel), Is.EqualTo(new[] { 0, 0, 3, 4, 5 }));
        Assert.That(configuration.Tiers.Take(2).Select(tier => tier.TargetItems.Single()), Is.EqualTo(new[] { "Pad Armor", "Dragon Armor" }));
        Assert.That(configuration.FindTier("Crystal Sword")?.BoxOfKundunLevel, Is.EqualTo(3));
        Assert.That(configuration.FindTier("Elemental Shield")?.RefusedItems, Is.EqualTo(new[] { "Elemental Shield" }));
        Assert.That(configuration.Tiers.SelectMany(t => t.TargetItems), Is.Unique);
    }

    /// <summary>
    /// Tests that the item exchange gives every excellent weapon, shield and armor of the Boxes of Kundun +3, +4 and +5, except the Dragon Shield,
    /// and that every item of its box levels is excellent and really comes from a box of this level.
    /// </summary>
    [Test]
    public void ItemExchangeGivesAllItemsOfHighBoxesOfKundun()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        var boxOfLuck = this._gameConfiguration.Items.Single(i => i.Group == 14 && i.Number == 11);
        var boxItems = new[] { 3, 4, 5 }.ToDictionary(
            level => level,
            level => boxOfLuck.DropItems.Single(g => g.SourceItemLevel == level + 7 && g.ItemType == SpecialItemType.Excellent).PossibleItems.Where(i => i.IsActive && i.Group <= 11).ToList());

        var missing = boxItems.Values.SelectMany(items => items).Select(i => i.Name.ValueInNeutralLanguage!).Distinct().Where(name => configuration.FindTier(name) is null);
        Assert.That(missing, Is.EquivalentTo(new[] { "Dragon Shield" }));
        foreach (var tier in configuration.Tiers.Where(t => t.BoxOfKundunLevel > 0))
        {
            var names = boxItems[tier.BoxOfKundunLevel].Select(i => i.Name.ValueInNeutralLanguage).ToList();

            // The Box of Kundun +3 has the Thunder Staff in the place of the Staff of Resurrection, which is given nevertheless.
            var others = tier.TargetItems.Except(names).Where(name => name != "Staff of Resurrection");
            Assert.That(others, Is.Empty, $"not in the Box of Kundun +{tier.BoxOfKundunLevel}");
            var definitions = this._gameConfiguration.Items.Where(i => tier.TargetItems.Contains(i.Name.ValueInNeutralLanguage!)).ToList();
            Assert.That(definitions, Has.Count.EqualTo(tier.TargetItems.Count));
            Assert.That(definitions.Where(d => !d.PossibleItemOptions.SelectMany(o => o.PossibleOptions).Any(o => object.Equals(o.OptionType, ItemOptionTypes.Excellent))), Is.Empty);
        }

        var lower = boxItems[3].Concat(boxItems[4]).ToHashSet();
        Assert.That(boxItems[5].Where(i => !lower.Contains(i)).Select(i => configuration.GetBoxOfKundunLevel(i)), Is.All.EqualTo(5));
    }

    /// <summary>
    /// Tests that every target item of the item exchange exists and is active in the classic data.
    /// </summary>
    [Test]
    public void ItemExchangeTargetsAreActiveItems()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn).GUID);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        var activeNames = this._gameConfiguration.Items.Where(i => i.IsActive).Select(i => i.Name.ValueInNeutralLanguage).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = configuration.Tiers.SelectMany(t => t.TargetItems).Where(name => !activeNames.Contains(name)).ToList();
        Assert.That(missing, Is.Empty);
    }

    /// <summary>
    /// Tests that at most 2 accounts can be logged in from one IP address.
    /// </summary>
    [Test]
    public void MaximumAccountsPerIpIsActiveWithTwo()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.MaximumConnectionsPerIpPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MaximumConnectionsPerIpPlugInConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(configuration?.MaximumConnectionsPerIp, Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that the update activates the limit of 2 accounts per IP address on an existing classic database,
    /// whose plugin configuration is still inactive with the former default of 3, and that applying it again doesn't add a second one.
    /// </summary>
    [Test]
    public async Task UpdateActivatesMaximumAccountsPerIpAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.MaximumConnectionsPerIpPlugIn).GUID;
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var existing = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        existing.IsActive = false;
        existing.SetConfiguration(new MUnique.OpenMU.GameLogic.PlugIns.MaximumConnectionsPerIpPlugInConfiguration { MaximumConnectionsPerIp = 3 }, referenceHandler);

        var update = new ClassicMaximumAccountsPerIpUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        Assert.That(plugIn.IsActive, Is.True);
        Assert.That(plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MaximumConnectionsPerIpPlugInConfiguration>(referenceHandler)?.MaximumConnectionsPerIp, Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that the update creates the plugin configuration of the account limit per IP address, when the database doesn't have it.
    /// </summary>
    [Test]
    public async Task UpdateCreatesMaximumAccountsPerIpAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.MaximumConnectionsPerIpPlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));

        await new ClassicMaximumAccountsPerIpUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).IsActive, Is.True);
    }

    /// <summary>
    /// Tests that the events can be entered without a limit, that only one account of an IP address can take part
    /// in the same Team vs Team, and that the announcements of the events don't tell a limit anymore.
    /// </summary>
    [Test]
    public void EventEntriesAreUnlimited()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(configuration?.MaximumAccountsPerIp, Is.EqualTo(1));
        Assert.That(configuration?.MaximumEntriesPerIpAndDay, Is.EqualTo(-1));
        this.AssertAnnouncementsTellNoEntryLimit();
    }

    /// <summary>
    /// Tests that the update activates the limit of one account per IP address in the Team vs Team on an existing classic database,
    /// whose plugin configuration is still inactive, and that applying it again doesn't add a second one.
    /// </summary>
    [Test]
    public async Task UpdateActivatesEventAccountsPerIpAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpPlugIn).GUID;
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var existing = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        existing.IsActive = false;
        existing.SetConfiguration(new MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpConfiguration { MaximumAccountsPerIp = 3 }, referenceHandler);
        var startPlugIns = this.GetEventStartPlugIns();
        foreach (var startPlugIn in startPlugIns)
        {
            // The former texts, together with a time which was changed by hand and has to stay.
            startPlugIn.CustomConfiguration = AddFormerEntryLimit(startPlugIn.CustomConfiguration!, "(once per day)")
                .Replace("00:02:00", "00:03:00", StringComparison.Ordinal);
        }

        var update = new ClassicEventAccountsPerIpUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpConfiguration>(referenceHandler);
        Assert.That(configuration?.MaximumAccountsPerIp, Is.EqualTo(1));
        Assert.That(configuration?.MaximumEntriesPerIpAndDay, Is.EqualTo(-1));
        this.AssertAnnouncementsTellNoEntryLimit();
        Assert.That(startPlugIns.Select(p => p.CustomConfiguration), Has.All.Contains("00:03:00"));
        Assert.That(new ClassicEventAccountsPerIpUpdatePlugIn().Version, Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that the update creates the plugin configuration of the account limit per IP address in events, when the database doesn't have it.
    /// </summary>
    [Test]
    public async Task UpdateCreatesEventAccountsPerIpAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpPlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));

        await new ClassicEventAccountsPerIpUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).IsActive, Is.True);
    }

    private IReadOnlyList<PlugInConfiguration> GetEventStartPlugIns()
    {
        Guid[] typeIds =
        [
            typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartPlugIn).GUID,
            typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartPlugIn).GUID,
            typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.ChaosCastleStartPlugIn).GUID,
        ];
        return typeIds.Select(id => this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == id)).ToList();
    }

    private void AssertAnnouncementsTellNoEntryLimit()
    {
        foreach (var (startPlugIn, command) in this.GetEventStartPlugIns().Zip(["/joinds", "/joinbc", "/joincc"]))
        {
            Assert.That(startPlugIn.CustomConfiguration!.Split($"minute(s)! Join with {command}.\""), Has.Length.AtLeast(3), "in the announcement and the opening message");
            Assert.That(startPlugIn.CustomConfiguration, Does.Not.Contain("per day"));
        }
    }

    private static string AddFormerEntryLimit(string configuration, string hint)
    {
        var result = Regex.Replace(configuration, "Join with (/join[a-z]+)\\.", $"Join with $1 {hint}.");
        Assert.That(result.Split(hint), Has.Length.AtLeast(3));
        return result;
    }

    /// <summary>
    /// Tests that one of the Devil Square, the Blood Castle and the Chaos Castle starts every hour, day and night,
    /// and that the Team vs Team starts between them, neither in the night nor during the Olympiad.
    /// </summary>
    [Test]
    public void EventsStartEveryHour()
    {
        var hourly = this.GetEventStartPlugIns().SelectMany(p => GetTimetable(p)).ToList();
        Assert.That(hourly.Order(), Is.EqualTo(Enumerable.Range(0, 24).Select(hour => new TimeOnly(hour, 0))));
        Assert.That(GetTimetable(this.GetEventStartPlugIns()[0]), Does.Contain(new TimeOnly(0, 0)).And.Contain(new TimeOnly(21, 0)));

        var teamVsTeam = GetTimetable(this.GetTeamVsTeamPlugIn());
        Assert.That(teamVsTeam, Is.EqualTo(new[] { new TimeOnly(14, 30), new TimeOnly(17, 30), new TimeOnly(19, 30), new TimeOnly(23, 30) }));
        var duration = MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamConfiguration.Default.PreStartMessageDelay + MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamConfiguration.Default.TaskDuration;
        Assert.That(duration, Is.LessThan(TimeSpan.FromMinutes(30)), "it ends before the next hourly event and the Olympiad");
        Assert.That(teamVsTeam.Where(t => t >= new TimeOnly(20, 0) && t < new TimeOnly(23, 0)), Is.Empty, "Olympiad");
    }

    /// <summary>
    /// Tests that the update sets the times of the events and removes the limit of entries on a database with the
    /// settings of the live server before it, that it keeps all other settings, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task HourlyEventsUpdateKeepsOtherSettingsAsync()
    {
        var entriesPlugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpPlugIn).GUID);
        var plugIns = this.GetEventStartPlugIns().Append(this.GetTeamVsTeamPlugIn()).ToList();
        var originals = plugIns.Append(entriesPlugIn).Select(p => (PlugIn: p, p.CustomConfiguration)).ToList();
        try
        {
            entriesPlugIn.CustomConfiguration = """{ "$id": "", "MaximumAccountsPerIp": 2, "MaximumEntriesPerIpAndDay": 4, "EntriesDirectoryPath": "Olympiad" }""";
            var expected = new List<string>();
            foreach (var plugIn in plugIns)
            {
                // Settings which were changed by hand have to stay.
                var changed = plugIn.CustomConfiguration!
                    .Replace("\"MinimumPlayers\": 4", "\"MinimumPlayers\": 6", StringComparison.Ordinal)
                    .Replace("\"MaximumPartyDistance\": 15", "\"MaximumPartyDistance\": 17", StringComparison.Ordinal)
                    .Replace("00:02:00", "00:03:00", StringComparison.Ordinal);
                expected.Add(changed);
                var former = JsonNode.Parse(changed)!;
                former["Timetable"]!["$values"] = new JsonArray("13:00:00", "19:00:00");
                plugIn.CustomConfiguration = former.ToJsonString();
                if (plugIn != plugIns[^1])
                {
                    plugIn.CustomConfiguration = AddFormerEntryLimit(plugIn.CustomConfiguration, "(4 per day per IP)");
                }
            }

            var update = new ClassicHourlyEventsUpdatePlugIn();
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
                foreach (var (plugIn, json) in plugIns.Zip(expected))
                {
                    Assert.That(JsonNode.DeepEquals(JsonNode.Parse(plugIn.CustomConfiguration!), JsonNode.Parse(json)), Is.True, plugIn.CustomConfiguration);
                }

                this.AssertAnnouncementsTellNoEntryLimit();
                var entries = entriesPlugIn.GetConfiguration<MUnique.OpenMU.GameLogic.MiniGames.EventAccountsPerIpConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
                Assert.That((entries.MaximumEntriesPerIpAndDay, entries.MaximumAccountsPerIp, entries.EntriesDirectoryPath), Is.EqualTo((-1, 2, "Olympiad")));
                Assert.That(entriesPlugIn.IsActive, Is.True);
            }
        }
        finally
        {
            foreach (var (plugIn, configuration) in originals)
            {
                plugIn.CustomConfiguration = configuration;
            }
        }
    }

    /// <summary>
    /// Tests that the monsters respawn fast in the Devil Square and the Blood Castle, and that the Devil Square has more of them.
    /// </summary>
    [Test]
    public void EventMonstersRespawnFast() => this.AssertEventMonstersRespawnFast();

    /// <summary>
    /// Tests that the update does the same on a database with the settings of the live server before it, that it keeps
    /// all other settings of the events and all other spawns, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task EventRespawnUpdateKeepsOtherSettingsAsync()
    {
        var plugIns = this.GetEventStartPlugIns();
        var originals = plugIns.Select(p => (PlugIn: p, p.CustomConfiguration)).ToList();
        var waveSpawns = this.GetDevilSquareWaveSpawns();
        var respawnDelays = this._gameConfiguration.Monsters.Select(m => (m.Number, m.RespawnDelay)).ToList();
        List<string> DescribeOtherSpawns() => this._gameConfiguration.Maps
            .SelectMany(m => m.MonsterSpawns.Except(waveSpawns).Select(s => $"{m.Number}/{m.Discriminator} {s.GetId()} {s.MonsterDefinition?.Number} {s.Quantity}")).ToList();
        var otherSpawns = DescribeOtherSpawns();
        try
        {
            var expected = new List<JsonNode>();
            foreach (var plugIn in plugIns)
            {
                // Settings which were changed by hand have to stay.
                var configuration = JsonNode.Parse(plugIn.CustomConfiguration!.Replace("00:02:00", "00:03:00", StringComparison.Ordinal))!;
                expected.Add(configuration.DeepClone());
                configuration.AsObject().Remove("MonsterRespawnDelay");
                plugIn.CustomConfiguration = configuration.ToJsonString();
            }

            foreach (var spawn in waveSpawns)
            {
                spawn.Quantity = 35;
            }

            var update = new ClassicEventRespawnUpdatePlugIn();
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
                this.AssertEventMonstersRespawnFast();
                foreach (var (plugIn, json) in plugIns.Zip(expected))
                {
                    Assert.That(JsonNode.DeepEquals(JsonNode.Parse(plugIn.CustomConfiguration!), json), Is.True, plugIn.CustomConfiguration);
                }

                Assert.That(DescribeOtherSpawns(), Is.EqualTo(otherSpawns), "the other spawns, e.g. of the bosses");
                Assert.That(this._gameConfiguration.Monsters.Select(m => (m.Number, m.RespawnDelay)), Is.EqualTo(respawnDelays), "the monsters on the hunting maps");
            }
        }
        finally
        {
            foreach (var (plugIn, configuration) in originals)
            {
                plugIn.CustomConfiguration = configuration;
            }

            foreach (var spawn in waveSpawns)
            {
                spawn.Quantity = ClassicEvents.DevilSquareMonsterQuantity;
            }
        }
    }

    /// <summary>
    /// Tests that the waves of the Devil Squares follow each other without an overlap, and that the last wave goes on during the boss wave.
    /// </summary>
    [Test]
    public void DevilSquareWavesDoNotOverlap()
    {
        var devilSquares = this._gameConfiguration.MiniGameDefinitions
            .Where(d => d.Type == MiniGameType.DevilSquare && d.GameLevel <= ClassicEvents.DevilSquareTierLevels.Count)
            .ToList();
        Assert.That(devilSquares, Has.Count.EqualTo(6));
        foreach (var devilSquare in devilSquares)
        {
            var waves = devilSquare.SpawnWaves.OrderBy(w => w.WaveNumber).Select(w => (w.WaveNumber, w.StartTime.TotalMinutes, w.EndTime.TotalMinutes));
            Assert.That(waves, Is.EqualTo(new[] { ((byte)1, 0.0, 5.0), ((byte)2, 5.0, 12.0), ((byte)3, 12.0, 20.0), ((byte)10, 15.0, 20.0) }), $"Devil Square {devilSquare.GameLevel}");
        }
    }

    /// <summary>
    /// Tests that the update lets the Golden Archer give jewels on a database with the settings of the live server before it,
    /// like a new database, that it keeps everything else, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task RenaJewelsUpdateKeepsOtherSettingsAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(p => p.TypeId == typeof(ItemRegistrationFeaturePlugIn).GUID);
        var original = plugIn.CustomConfiguration;
        AssertArcher(5_000_000);
        try
        {
            // The text of the live server, with another amount of zen and a rule for another NPC, which were changed by hand.
            plugIn.CustomConfiguration = """
                {
                  "$id": "",
                  "Rules": {
                    "$id": "",
                    "$values": [
                      { "$id": "", "NpcNumber": 500, "AcceptedItemGroup": 14, "AcceptedItemNumber": 0, "RequiredItemsCount": 1, "RewardZen": 1000, "RewardDropItemGroup": null },
                      { "$id": "", "NpcNumber": 236, "AcceptedItemGroup": 14, "AcceptedItemNumber": 21, "RequiredItemsCount": 1, "RewardZen": 7000000, "RewardDropItemGroup": null }
                    ]
                  }
                }
                """;
            string? first = null;
            for (var run = 0; run < 2; run++)
            {
                await new ClassicRenaJewelsUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
                AssertArcher(7_000_000);
                Assert.That(GetRules().Single(r => r.NpcNumber == 500), Has.Property("ItemsPerBonus").Zero.And.Property("RewardZen").EqualTo(1000));
                first ??= plugIn.CustomConfiguration;
                Assert.That(plugIn.CustomConfiguration, Is.EqualTo(first));
            }
        }
        finally
        {
            plugIn.CustomConfiguration = original;
        }

        ICollection<NpcItemRegistrationRule> GetRules()
            => plugIn.GetConfiguration<ItemRegistrationConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.Rules;

        void AssertArcher(int zen)
        {
            var rule = GetRules().Single(r => r.NpcNumber == 236);
            Assert.That((rule.AcceptedItemGroup, rule.AcceptedItemNumber, rule.AcceptedItemLevel, rule.RequiredItemsCount, rule.RewardZen, rule.ItemsPerBonus), Is.EqualTo((14, 21, 0, 1, zen, 10)));
            Assert.That(rule.GetBonusItemDefinitions(this._gameConfiguration).Select(i => i.Name.ToString()), Is.EqualTo(new[] { "Jewel of Bless", "Jewel of Soul", "Jewel of Chaos" }));
        }
    }

    private List<MonsterSpawnArea> GetDevilSquareWaveSpawns()
        => this._gameConfiguration.MiniGameDefinitions
            .Where(d => d.Type == MiniGameType.DevilSquare && d.GameLevel <= ClassicEvents.DevilSquareTierLevels.Count)
            .SelectMany(d => d.Entrance!.Map!.MonsterSpawns)
            .Where(s => s.SpawnTrigger == SpawnTrigger.AutomaticDuringWave)
            .ToList();

    private void AssertEventMonstersRespawnFast()
    {
        var startPlugIns = this.GetEventStartPlugIns();
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        Assert.That(startPlugIns[0].GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartConfiguration>(referenceHandler)!.MonsterRespawnDelay, Is.EqualTo(TimeSpan.FromSeconds(3)));
        Assert.That(startPlugIns[1].GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartConfiguration>(referenceHandler)!.MonsterRespawnDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
        Assert.That(startPlugIns[2].CustomConfiguration, Does.Not.Contain("MonsterRespawnDelay"), "in the Chaos Castle, the last one standing wins");

        var waveSpawns = this.GetDevilSquareWaveSpawns();
        Assert.That(waveSpawns, Has.Count.EqualTo(6 * 3 * 2), "six tiers with three waves of two kinds");
        Assert.That(waveSpawns.Select(s => s.Quantity), Is.All.EqualTo(50));
        var bosses = this._gameConfiguration.MiniGameDefinitions
            .Where(d => d.Type == MiniGameType.DevilSquare)
            .SelectMany(d => d.Entrance!.Map!.MonsterSpawns)
            .Where(s => s.SpawnTrigger == SpawnTrigger.OnceAtWaveStart);
        Assert.That(bosses.Select(s => s.Quantity), Is.All.EqualTo(5));
    }

    private PlugInConfiguration GetTeamVsTeamPlugIn()
        => this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamPlugIn).GUID);

    private static List<TimeOnly> GetTimetable(PlugInConfiguration plugIn)
        => JsonNode.Parse(plugIn.CustomConfiguration!)!["Timetable"]!["$values"]!.AsArray().Select(t => TimeOnly.Parse(t!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)).ToList();

    /// <summary>
    /// Tests that the monsters of Tarkan, Icarus and Aida drop excellent items between the Legendary, Dragon and Guardian sets (50)
    /// and below the Grand Soul and Dark Phoenix sets (69), and that these limits are really the borders of the named sets.
    /// </summary>
    [Test]
    public void ExcellentDropLevelsOfTarkanAndIcarusAreActive()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.MapExcellentDropLevelsPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MapExcellentDropLevelsConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(
            configuration.Maps.Select(m => (m.MapNumber, m.MinimumDropLevel, m.MaximumDropLevel)),
            Is.EquivalentTo(new (short, int, int)[] { (8, 50, 69), (10, 50, 69), (33, 50, 69) }));

        int DropLevel(byte group, short number) => this._gameConfiguration.Items.Single(i => i.Group == group && i.Number == number).DropLevel;
        Assert.That(DropLevel(7, 3), Is.EqualTo(ClassicPlugInDefaults.HighMapsMinimumExcellentDropLevel), "Legendary Helm");
        Assert.That(DropLevel(10, 14), Is.EqualTo(ClassicPlugInDefaults.HighMapsMinimumExcellentDropLevel), "Guardian Gloves");
        Assert.That(DropLevel(10, 1), Is.GreaterThan(ClassicPlugInDefaults.HighMapsMinimumExcellentDropLevel), "Dragon Gloves");
        Assert.That(DropLevel(8, 9), Is.LessThan(ClassicPlugInDefaults.HighMapsMinimumExcellentDropLevel), "Plate Armor");
        Assert.That(DropLevel(10, 18), Is.EqualTo(ClassicPlugInDefaults.HighMapsMaximumExcellentDropLevel + 1), "Grand Soul Gloves");
        Assert.That(DropLevel(10, 17), Is.GreaterThan(ClassicPlugInDefaults.HighMapsMaximumExcellentDropLevel), "Dark Phoenix Gloves");
        Assert.That(DropLevel(8, 1), Is.LessThanOrEqualTo(ClassicPlugInDefaults.HighMapsMaximumExcellentDropLevel), "Dragon Armor");
    }

    /// <summary>
    /// Tests that the update activates the excellent item drop levels of Tarkan and Icarus on an existing classic database
    /// which doesn't have the plugin configuration yet, and that applying it again doesn't add a second one.
    /// </summary>
    [Test]
    public async Task UpdateActivatesExcellentDropLevelsAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.MapExcellentDropLevelsPlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));

        var update = new ClassicExcellentDropLevelsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MapExcellentDropLevelsConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(configuration.Maps, Has.Count.EqualTo(3));
    }

    /// <summary>
    /// Tests that the Castle Siege participants receive 5 Boxes of Kundun +4 and that monsters drop the Sign of Lord (Rena +3).
    /// </summary>
    [Test]
    public void CastleSiegeRewardsAndSignOfLordDropAreConfigured()
    {
        this.AssertCastleSiegeRewardsAndSignOfLordDrop();
    }

    /// <summary>
    /// Tests that the update configures the Castle Siege rewards and the Sign of Lord drop on an existing classic database
    /// which doesn't have them yet, and that applying it again doesn't add a second drop group.
    /// </summary>
    [Test]
    public async Task UpdateConfiguresCastleSiegeRewardsAndSignOfLordDropAsync()
    {
        var castleSiege = this._gameConfiguration.CastleSiegeConfiguration!;
        castleSiege.RewardItemDefinition = null;
        castleSiege.RewardItemLevel = 0;
        castleSiege.RewardItemCount = 0;
        castleSiege.ParticipantRewardMinSeconds = 60;
        var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicCastleSiege.GetSignOfLordDropId());
        this._gameConfiguration.DropItemGroups.Remove(dropGroup);
        foreach (var map in this._gameConfiguration.Maps)
        {
            map.DropItemGroups.Remove(dropGroup);
        }

        var update = new ClassicCastleSiegeRewardsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertCastleSiegeRewardsAndSignOfLordDrop();
    }

    /// <summary>
    /// Tests that the Signs of Lord stack in the inventory, but not with a normal Rena.
    /// </summary>
    [Test]
    public void SignOfLordIsStackable()
    {
        this.AssertSignOfLordStacks();
    }

    /// <summary>
    /// Tests that the update makes the Signs of Lord of an existing classic database stackable, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateMakesSignOfLordStackableAsync()
    {
        this._gameConfiguration.CastleSiegeConfiguration!.SignOfLordItemDefinition!.Durability = 1;

        var update = new ClassicSignOfLordStackUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertSignOfLordStacks();
    }

    /// <summary>
    /// Tests that only the first game server hosts the Castle Siege, because all game servers share the castle data.
    /// </summary>
    [Test]
    public void CastleSiegeIsHostedByTheFirstGameServerOnly()
    {
        this.AssertCastleSiegeGameServer();
    }

    /// <summary>
    /// Tests that the update lets only the first game server host the Castle Siege on an existing classic database
    /// which runs it on every server, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateLetsOnlyTheFirstGameServerHostTheCastleSiegeAsync()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.CastleSiege.CastleSiegePlugIn).GUID);
        plugInConfiguration.CustomConfiguration = null;

        var update = new ClassicCastleSiegeGameServerUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertCastleSiegeGameServer();
    }

    /// <summary>
    /// Tests that clearing the killer status with /pkclear costs 2,000,000,000 zen, regardless of the number of kills.
    /// </summary>
    [Test]
    public void PkClearCostsTwoBillionZen()
    {
        this.AssertPkClearCost();
    }

    /// <summary>
    /// Tests that the update sets the /pkclear cost on an existing classic database which has no configuration for it,
    /// and that applying it again doesn't add a second configuration.
    /// </summary>
    [Test]
    public async Task UpdateSetsPkClearCostAsync()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.PkClearChatCommandPlugIn).GUID);
        this._gameConfiguration.PlugInConfigurations.Remove(plugInConfiguration);

        var update = new ClassicPkClearCostUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertPkClearCost();
    }

    /// <summary>
    /// Tests that /resetstats is active, from level 50 on for 1,000,000,000 zen.
    /// </summary>
    [Test]
    public void StatResetRequiresLevelAndZen()
    {
        this.AssertStatResetRequirements();
    }

    /// <summary>
    /// Tests that the update sets the requirements of /resetstats on an existing classic database, keeps the other settings,
    /// and that applying it again changes nothing.
    /// </summary>
    /// <param name="hasConfiguration">If set to <c>true</c>, the database has a configuration with the former level.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task UpdateSetsStatResetRequirementsAsync(bool hasConfiguration)
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.StatResetFeaturePlugIn).GUID);
        if (hasConfiguration)
        {
            plugInConfiguration.IsActive = false;
            plugInConfiguration.SetConfiguration(new MUnique.OpenMU.GameLogic.Resets.StatResetConfiguration { RequiredLevel = 200, RequiredMoney = 5, MoveHome = false }, referenceHandler);
        }
        else
        {
            this._gameConfiguration.PlugInConfigurations.Remove(plugInConfiguration);
        }

        var update = new ClassicStatResetRequirementsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = this.AssertStatResetRequirements();
        Assert.That(configuration.MoveHome, Is.EqualTo(!hasConfiguration));
        Assert.That(configuration.LogOut, Is.True);
    }

    /// <summary>
    /// Tests that the PvP class balance is active with the factors of <see cref="ClassicPvpClassBalance"/>.
    /// </summary>
    [Test]
    public void PvpClassBalanceIsActive()
    {
        this.AssertPvpClassBalance();
    }

    /// <summary>
    /// Tests that the update activates the PvP class balance on an existing classic database, with and without
    /// a configuration of the plugin, and that applying it again changes nothing.
    /// </summary>
    /// <param name="hasConfiguration">If set to <c>true</c>, the database has an inactive configuration without points.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task UpdateActivatesPvpClassBalanceAsync(bool hasConfiguration)
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).GUID);
        if (hasConfiguration)
        {
            plugInConfiguration.IsActive = false;
            plugInConfiguration.SetConfiguration(new MUnique.OpenMU.GameLogic.PvP.PvpClassBalanceConfiguration(), new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        }
        else
        {
            this._gameConfiguration.PlugInConfigurations.Remove(plugInConfiguration);
        }

        var update = new ClassicPvpClassBalanceUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertPvpClassBalance();
    }

    /// <summary>
    /// Tests that the classic data contains the class balance, see <see cref="ClassicClassBalance"/>.
    /// </summary>
    [Test]
    public void ClassesAreBalanced()
    {
        this.AssertClassBalance();
    }

    /// <summary>
    /// Tests that the update balances the classes of an existing classic database, which still has
    /// the values of the Season 6 data or of the first version of the balance, and that applying it
    /// a second time changes nothing.
    /// </summary>
    /// <param name="fromFirstVersion">If set to <c>true</c>, the database has the values of the first version of the balance.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task UpdateBalancesClassesAsync(bool fromFirstVersion)
    {
        this._gameConfiguration.Attributes.Single(a => a == Stats.SoulBarrierReceiveDecrement).MaximumValue = fromFirstVersion ? 0.4f : 0.7f;
        this._gameConfiguration.Attributes.Single(a => a == Stats.SkillMultiplier).MaximumValue = null;
        foreach (var swellLife in this.GetSwellLifeHealthIncreases())
        {
            swellLife.Boost!.MaximumValue = 2;
        }

        foreach (var characterClass in this.GetClasses(0, 2, 3))
        {
            GetRelationship(characterClass, Stats.MagicSpeed, Stats.TotalAgility).InputOperand = 0.1f;
        }

        foreach (var characterClass in this.GetClasses(12, 13))
        {
            this.SetBaseValue(characterClass, Stats.WizardryBaseDmgIncrease, fromFirstVersion ? 0.7f : 1);
            GetRelationship(characterClass, Stats.MagicSpeed, Stats.TotalAgility).InputOperand = 0.05f;
            if (!fromFirstVersion)
            {
                foreach (var points in characterClass.BaseAttributeValues.Where(v => v.Definition == Stats.PointsPerReset).ToList())
                {
                    characterClass.BaseAttributeValues.Remove(points);
                }
            }
        }

        foreach (var characterClass in this.GetClasses(8, 10, 11))
        {
            this.SetBaseValue(characterClass, Stats.AttackDamageIncrease, 1);
            GetRelationship(characterClass, Stats.AttackRatePvp, Stats.TotalAgility).InputOperand = 0.6f;
        }

        foreach (var characterClass in this.GetClasses(4, 6, 7))
        {
            this.SetBaseValue(characterClass, Stats.SkillMultiplier, fromFirstVersion ? 2.5f : 2);
            GetRelationship(characterClass, Stats.SkillMultiplier, Stats.TotalEnergy).InputOperand = fromFirstVersion ? 0.0006f : 0.001f;
        }

        var update = new ClassicClassBalanceUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertClassBalance();
        var counts = this._gameConfiguration.CharacterClasses.Select(c => c.BaseAttributeValues.Count).ToList();

        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertClassBalance();
        Assert.That(this._gameConfiguration.CharacterClasses.Select(c => c.BaseAttributeValues.Count), Is.EqualTo(counts));
    }

    /// <summary>
    /// Tests that the update balances the classes of an existing classic database, which has the values
    /// of the second version of the balance. The third version only changed these two values.
    /// </summary>
    [Test]
    public async Task UpdateBalancesClassesFromSecondVersionAsync()
    {
        this._gameConfiguration.Attributes.Single(a => a == Stats.SoulBarrierReceiveDecrement).MaximumValue = 0.45f;
        foreach (var characterClass in this.GetClasses(8, 10, 11))
        {
            this.SetBaseValue(characterClass, Stats.AttackDamageIncrease, 1.3f);
        }

        var update = new ClassicClassBalanceUpdatePlugIn();
        Assert.That(update.Version, Is.GreaterThan(2), "the installed second version must be updated");
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertClassBalance();
    }

    /// <summary>
    /// Tests that the update strengthens the strength Magic Gladiator of an existing classic database, which has the
    /// values of the third version of the balance (the Season 6 relationships of the strength), and that applying it
    /// a second time doesn't add the new relationships twice.
    /// </summary>
    [Test]
    public async Task UpdateStrengthensStrengthMagicGladiatorAsync()
    {
        foreach (var characterClass in this.GetClasses(12, 13))
        {
            GetRelationship(characterClass, Stats.MinimumPhysBaseDmg, Stats.TotalStrength).InputOperand = 1f / 6;
            GetRelationship(characterClass, Stats.MaximumPhysBaseDmg, Stats.TotalStrength).InputOperand = 1f / 4;
            foreach (var added in characterClass.AttributeCombinations
                         .Where(r => r.InputAttribute == Stats.TotalStrength && (r.TargetAttribute == Stats.DefenseBase || r.TargetAttribute == Stats.SkillMultiplier))
                         .ToList())
            {
                characterClass.AttributeCombinations.Remove(added);
            }
        }

        var update = new ClassicClassBalanceUpdatePlugIn();
        Assert.That(update.Version, Is.EqualTo(4), "the installed third version must be updated");
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertClassBalance();
        var counts = this._gameConfiguration.CharacterClasses.Select(c => c.AttributeCombinations.Count).ToList();

        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertClassBalance();
        Assert.That(this._gameConfiguration.CharacterClasses.Select(c => c.AttributeCombinations.Count), Is.EqualTo(counts));
        foreach (var characterClass in this.GetClasses(4, 6, 7, 0, 2, 3, 8, 10, 11))
        {
            Assert.That(
                characterClass.AttributeCombinations.Any(r => r.InputAttribute == Stats.TotalStrength && (r.TargetAttribute == Stats.DefenseBase || r.TargetAttribute == Stats.SkillMultiplier)),
                Is.False,
                characterClass.Name.ValueInNeutralLanguage);
        }
    }

    /// <summary>
    /// Tests that the Crystal of Flame Strike and the Scroll of Gigantic Storm of the Magic Gladiator are active
    /// and sold by Hanzo the Blacksmith only.
    /// </summary>
    [Test]
    public void MagicGladiatorSkillsAreSold()
    {
        this.AssertMagicGladiatorSkillsAreSold();
    }

    /// <summary>
    /// Tests that the update activates the Crystal of Flame Strike and the Scroll of Gigantic Storm of an existing
    /// classic database and puts them into the store of Hanzo the Blacksmith, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task MagicGladiatorSkillsUpdateIsRepeatableAsync()
    {
        var hanzo = this._gameConfiguration.Monsters.Single(m => m.Number == 251).MerchantStore!;
        foreach (var definition in this._gameConfiguration.Items.Where(ClassicMagicGladiatorSkills.IsMagicGladiatorSkillItem))
        {
            definition.IsActive = false;
            foreach (var item in hanzo.Items.Where(i => i.Definition == definition).ToList())
            {
                hanzo.Items.Remove(item);
            }
        }

        var update = new ClassicMagicGladiatorSkillsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertMagicGladiatorSkillsAreSold();
        this.AssertSecondClassSkillsAreSold();
        Assert.That(update.DependsOn.Select(d => d.Key), Does.Contain(typeof(ClassicSecondClassSkillsUpdatePlugIn).GUID));
    }

    /// <summary>
    /// Tests that the Crystal of Multi-Shot is active and sold by Elf Lala only.
    /// </summary>
    [Test]
    public void MultiShotIsSold()
    {
        this.AssertMultiShotIsSold();
    }

    /// <summary>
    /// Tests that the update activates the Crystal of Multi-Shot of an existing classic database, puts it into the
    /// store of Elf Lala and sets the PvP class balance again, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task MultiShotUpdateIsRepeatableAsync()
    {
        var lala = this._gameConfiguration.Monsters.Single(m => m.Number == 242).MerchantStore!;
        foreach (var definition in this._gameConfiguration.Items.Where(ClassicElfSkills.IsElfSkillItem))
        {
            definition.IsActive = false;
            foreach (var item in lala.Items.Where(i => i.Definition == definition).ToList())
            {
                lala.Items.Remove(item);
            }
        }

        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).GUID);
        plugInConfiguration.SetConfiguration(new MUnique.OpenMU.GameLogic.PvP.PvpClassBalanceConfiguration(), new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());

        var update = new ClassicMultiShotUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertMultiShotIsSold();
        this.AssertMagicGladiatorSkillsAreSold();
        this.AssertSecondClassSkillsAreSold();
        this.AssertPvpClassBalance();
    }

    /// <summary>
    /// Checks fresh Elf skill damage and the upgrade from the original gear balance without skill overrides.
    /// </summary>
    [Test]
    public async Task PvpClassBalancePreservesElfMonsterDamageAsync()
    {
        var multiShot = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.MultiShot);
        var iceArrow = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.IceArrow);
        AssertMultipliers(multiShot, ClassicElfSkills.MultiShotPvpMultiplier, 1f);
        AssertMultipliers(iceArrow, ClassicElfSkills.IceArrowPvpMultiplier, 2f);

        var update = new ClassicPvpClassBalanceGearUpdatePlugIn();
        var updates = await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false);
        var entry = updates.FirstOrDefault(u => u.Key == update.Key) ?? this._context.CreateNew<ConfigurationUpdate>();
        entry.Key = update.Key;
        entry.Version = 1;
        foreach (var relationship in multiShot.AttributeRelationships.Where(r => r.TargetAttribute == Stats.SkillFinalMultiplier || r.TargetAttribute == Stats.SkillFinalMultiplierPvm).ToList())
        {
            multiShot.AttributeRelationships.Remove(relationship);
        }

        iceArrow.AttributeRelationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplier).InputOperand = 2f;
        iceArrow.AttributeRelationships.Remove(iceArrow.AttributeRelationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplierPvm));

        for (var run = 0; run < 2; run++)
        {
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            Assert.That(entry.Version, Is.EqualTo(update.Version));
            AssertMultipliers(multiShot, ClassicElfSkills.MultiShotPvpMultiplier, 1f);
            AssertMultipliers(iceArrow, ClassicElfSkills.IceArrowPvpMultiplier, 2f);
            this.AssertPvpClassBalance();
        }

        static void AssertMultipliers(Skill skill, float playerFactor, float monsterFactor)
        {
            var relationships = skill.AttributeRelationships;
            var pvp = relationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplier && r.InputAttribute == Stats.SkillMultiplier);
            var pvm = relationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplierPvm);
            if (skill.Number == (short)Skills.SkillNumber.MultiShot)
            {
                var extra = relationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplier && r.InputAttribute == Stats.ExtraProjectiles);
                Assert.That(extra.InputOperator, Is.EqualTo(AttributeSystem.InputOperator.ExponentiateByAttribute));
                Assert.That(extra.AggregateType, Is.EqualTo(AttributeSystem.AggregateType.Multiplicate));
                Assert.That(extra.InputOperand, Is.EqualTo(0.5f));
            }

            Assert.That(pvp.InputOperand, Is.EqualTo(playerFactor));
            Assert.That(pvm.InputAttribute, Is.EqualTo(Stats.SkillMultiplier));
            Assert.That(pvm.InputOperand, Is.EqualTo(monsterFactor));
        }
    }

    /// <summary>
    /// Tests that Flame Strike deals less damage to players, see <see cref="ClassicMagicGladiatorSkills"/>,
    /// in fresh data and by the <see cref="ClassicPvpClassBalanceGearUpdatePlugIn"/> in existing data.
    /// Monsters keep its damage.
    /// </summary>
    [Test]
    public async Task FlameStrikeDealsLessDamageToPlayersAsync()
    {
        var flameStrike = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.FlameStrike);

        void AssertMultipliers(string state)
        {
            var relationships = flameStrike.AttributeRelationships;
            var pvp = relationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplier);
            var pvm = relationships.Single(r => r.TargetAttribute == Stats.SkillFinalMultiplierPvm);
            Assert.That(pvp.InputAttribute, Is.EqualTo(Stats.SkillMultiplier), state);
            Assert.That(pvp.InputOperand, Is.EqualTo(ClassicMagicGladiatorSkills.FlameStrikePvpMultiplier), state);
            Assert.That(pvm.InputAttribute, Is.EqualTo(Stats.SkillMultiplier), state);
            Assert.That(pvm.InputOperand, Is.EqualTo(1f), state);
        }

        AssertMultipliers("fresh data");

        // Data from before the twelfth version of the balance update has no multipliers for this skill.
        foreach (var relationship in flameStrike.AttributeRelationships.Where(r => r.TargetAttribute == Stats.SkillFinalMultiplier || r.TargetAttribute == Stats.SkillFinalMultiplierPvm).ToList())
        {
            flameStrike.AttributeRelationships.Remove(relationship);
        }

        var update = new ClassicPvpClassBalanceGearUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertMultipliers("updated data");
    }

    /// <summary>
    /// Checks that the vitality limit of the potions in PvP finds the health of every classic class:
    /// a base value and relationships which add the level and the total vitality times a factor to the maximum health.
    /// </summary>
    /// <param name="classNumber">The number of the character class.</param>
    /// <param name="vitalityFactor">The health per point of vitality.</param>
    [TestCase(0, 2f)]
    [TestCase(2, 2f)]
    [TestCase(4, 3f)]
    [TestCase(6, 3f)]
    [TestCase(8, 2f)]
    [TestCase(10, 2f)]
    [TestCase(12, 2f)]
    public void PotionLimitFindsTheVitalityHealthOfEveryClass(int classNumber, float vitalityFactor)
    {
        var characterClass = this._gameConfiguration.CharacterClasses.Single(c => c.Number == classNumber);
        var health = characterClass.AttributeCombinations
            .Where(r => r.TargetAttribute == Stats.MaximumHealth && r is { AggregateType: MUnique.OpenMU.AttributeSystem.AggregateType.AddRaw, InputOperator: MUnique.OpenMU.AttributeSystem.InputOperator.Multiply, OperandAttribute: null })
            .ToList();

        Assert.That(health.Where(r => r.InputAttribute == Stats.TotalVitality).Select(r => r.InputOperand), Is.EqualTo(new[] { vitalityFactor }));
        Assert.That(health.Any(r => r.InputAttribute == Stats.TotalLevel || r.InputAttribute == Stats.Level), Is.True);
        Assert.That(characterClass.BaseAttributeValues.Where(v => v.Definition == Stats.MaximumHealth).Sum(v => v.Value), Is.GreaterThan(0));
    }

    /// <summary>
    /// Checks the upgrade from class-only, class matchup and single-level equipment tables,
    /// and from the tables without the vitality limit of the potions.
    /// </summary>
    /// <param name="version">The previously installed update version.</param>
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    [TestCase(7)]
    [TestCase(8)]
    [TestCase(9)]
    [TestCase(10)]
    [TestCase(11)]
    [TestCase(12)]
    [TestCase(13)]
    [TestCase(14)]
    [TestCase(15)]
    [TestCase(16)]
    public async Task PvpClassBalanceUpgradesOlderTablesAsync(int version)
    {
        var update = new ClassicPvpClassBalanceGearUpdatePlugIn();
        var updates = await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false);
        var entry = updates.FirstOrDefault(u => u.Key == update.Key) ?? this._context.CreateNew<ConfigurationUpdate>();
        entry.Key = update.Key;
        entry.Version = version;

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).GUID);
        var previous = ClassicPvpClassBalance.CreateConfiguration();

        if (version < 14)
        {
            // No version before the fourteenth reduced the damage of a vanished attacker or the combo bonus, or raised the damage because of vitality.
            previous.VanishedDamageFactor = 1;
            previous.ComboBonusFactor = 1;
            previous.VitalityDamages.Clear();
        }

        // No version before the thirteenth had the class adjustments, and none before the fourteenth the adjusted matchups of every pairing.
        // The Elf's line against the Knight is the one of the sixteenth, the fifteenth, the fourteenth, the thirteenth or the twelfth version.
        float[] elfAgainstKnight = version switch
        {
            16 => [1f, 0.853f, 0.853f, 0.867f, 0.783f, 0.767f, 0.749f, 0.774f],
            15 => [1f, 0.853f, 0.832f, 0.809f, 0.743f, 0.726f, 0.724f, 0.774f],
            14 => [1f, 0.864f, 0.799f, 0.751f, 0.678f, 0.676f, 0.707f, 0.74f],
            13 => [1f, 1.08f, 1.08f, 0.963f, 0.808f, 0.825f, 0.842f, 0.832f],
            _ => [1f, 1.08f, 1.08f, 1.07f, 0.95f, 0.97f, 0.99f, 1.04f],
        };
        foreach (var (point, factor) in previous.Matchups.Where(p => p is { CharacterClass: 8, DefenderClass: 4 }).OrderBy(p => p.Stage).Zip(elfAgainstKnight))
        {
            point.PhysicalDamageFactor = factor;
            point.WizardryDamageFactor = factor;
        }

        if (version < 11)
        {
            // No version before the eleventh had the weapon factor.
            previous.WeaponFactorExponent = 0;
            previous.WeaponFactorStartStage = 0;
            previous.WeaponFactorFullStage = 0;
            previous.WeaponReferences.Clear();
        }

        if (version < 10)
        {
            // No version before the tenth reduced the second hit of the Wizard's Evil Spirit.
            foreach (var evilSpirit in previous.RepeatedHits.Where(r => r.SkillNumber == (short)Skills.SkillNumber.EvilSpirit).ToList())
            {
                previous.RepeatedHits.Remove(evilSpirit);
            }
        }

        if (version < 9)
        {
            // No version before the ninth reduced the repeated Multi-Shot arrows, and the Elf had lower factors against the Knight.
            previous.RepeatedHits.Clear();
            foreach (var point in previous.Matchups.Where(p => p is { CharacterClass: 8, DefenderClass: 4 }))
            {
                point.PhysicalDamageFactor *= 0.78f;
                point.WizardryDamageFactor *= 0.78f;
            }
        }

        if (version < 8)
        {
            // No version before the eighth limited the vitality for the potions.
            previous.PotionVitalityShare = 0;
        }

        if (version == 2)
        {
            previous.Matchups.Clear();
        }

        if (version == 6)
        {
            // The sixth version had no Kundun +5 sets above +11.
            previous.EquipmentProfiles = previous.EquipmentProfiles.Where(p => p.EquipmentGroup == 1 || p.ItemLevel <= 11).ToList();
            previous.EquipmentMatchups = previous.EquipmentMatchups.Where(p => p.EquipmentGroup == 1 || p.ItemLevel <= 11).ToList();
        }
        else if (version == 5)
        {
            // The fifth version had no equipment groups and no exchange sets above +9.
            previous.EquipmentProfiles = previous.EquipmentProfiles.Where(p => p.EquipmentGroup == 0 || p.ItemLevel == 9).ToList();
            previous.EquipmentMatchups = previous.EquipmentMatchups.Where(p => p.EquipmentGroup == 0 || p.ItemLevel == 9).ToList();
            foreach (var profile in previous.EquipmentProfiles)
            {
                profile.EquipmentGroup = 0;
            }

            foreach (var point in previous.EquipmentMatchups)
            {
                point.EquipmentGroup = 0;
            }
        }
        else if (version == 4)
        {
            previous.EquipmentProfiles = previous.EquipmentProfiles.Where(p => p.ItemLevel == 10).ToList();
            previous.EquipmentMatchups = previous.EquipmentMatchups.Where(p => p.ItemLevel == 10).ToList();
            foreach (var point in previous.EquipmentMatchups)
            {
                point.ItemLevel = null;
            }
        }
        else if (version <= 3)
        {
            previous.EquipmentProfiles.Clear();
            previous.EquipmentMatchups.Clear();
        }

        plugIn.SetConfiguration(previous, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        for (var run = 0; run < 2; run++)
        {
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            Assert.That(entry.Version, Is.EqualTo(17));
            this.AssertPvpClassBalance();
        }
    }

    /// <summary>
    /// Tests the matchup factors of each class at every stage: the factors of the twelfth version of the balance update
    /// times the adjustments of the class and of the pairing. The low levels up to stage 300 keep the original balance.
    /// </summary>
    /// <param name="attacker">The class line of the attacker.</param>
    /// <param name="defender">The class line of the defender.</param>
    /// <param name="isPhysical">Whether the physical or the wizardry factor is checked.</param>
    /// <param name="factors">The factors of the twelfth version by stage.</param>
    /// <param name="adjustments">The adjustments of the class by stage.</param>
    /// <param name="pairing">The adjustments of the pairing by stage; <c>null</c> if it has none.</param>
    [TestCase(4, 8, true, new[] { 1f, 1.18f, 1.19f, 1.20f, 1.29f, 1.34f, 1.27f, 1.25f }, new[] { 1f, 0.95f, 0.95f, 1.05f, 1.15f, 1.15f, 1.15f, 1.25f }, new[] { 1f, 1.59f, 1.56f, 1.41f, 1.30f, 1.35f, 1.54f, 1.36f }, TestName = "Knight against Elf")]
    [TestCase(4, 0, true, new[] { 1f, 1.28f, 1.05f, 1.14f, 1.12f, 1.26f, 1.41f, 1.38f }, new[] { 1f, 0.95f, 0.95f, 1.05f, 1.15f, 1.15f, 1.15f, 1.25f }, new[] { 1f, 1.63f, 2.12f, 1.80f, 1.62f, 1.29f, 1.19f, 1.38f }, TestName = "Knight against Wizard")]
    [TestCase(4, 12, true, new[] { 1f, 1.16f, 1.11f, 1.03f, 0.96f, 1.09f, 1f, 1f }, new[] { 1f, 0.95f, 0.95f, 1.05f, 1.15f, 1.15f, 1.15f, 1.25f }, new[] { 1f, 1.54f, 1.63f, 1.61f, 1.68f, 1.70f, 1.87f, 1.82f }, TestName = "Knight against Gladiator")]
    [TestCase(12, 4, true, new[] { 1f, 1.61f, 1.52f, 1.29f, 1.33f, 1.53f, 1.40f, 1.43f }, new[] { 1f, 1f, 1f, 0.95f, 0.90f, 0.90f, 0.90f, 0.90f }, new[] { 1f, 0.86f, 0.79f, 0.86f, 0.86f, 0.79f, 0.77f, 0.82f }, TestName = "Strength Gladiator against Knight")]
    [TestCase(12, 4, false, new[] { 1f, 1.29f, 1.16f, 1f, 1.05f, 1.01f, 1.16f, 1.34f }, new[] { 1f, 1.10f, 1.10f, 1.05f, 1.10f, 1.10f, 1.10f, 1.10f }, new[] { 1f, 0.93f, 0.87f, 0.86f, 0.79f, 0.85f, 0.72f, 0.72f }, TestName = "Energy Gladiator against Knight")]
    [TestCase(0, 4, false, new[] { 1f, 0.84f, 1f, 0.91f, 0.98f, 0.94f, 0.94f, 1.05f }, new[] { 1f, 1f, 1f, 1f, 1.05f, 1.05f, 1.05f, 1.05f }, new[] { 1f, 1.34f, 1.16f, 1.11f, 0.97f, 0.99f, 1f, 0.81f }, TestName = "Wizard against Knight")]
    [TestCase(8, 12, true, new[] { 1f, 0.90f, 1f, 1.09f, 1.05f, 1.03f, 1f, 1.09f }, new[] { 1f, 1f, 1f, 0.90f, 0.85f, 0.85f, 0.85f, 0.80f }, new[] { 1f, 1.01f, 1.05f, 0.99f, 1.02f, 0.99f, 0.96f, 0.99f }, TestName = "Elf against Gladiator")]
    [TestCase(12, 0, true, new[] { 1f, 1.16f, 1.26f, 1.13f, 1.08f, 1.01f, 0.89f, 0.81f }, new[] { 1f, 1f, 1f, 0.95f, 0.90f, 0.90f, 0.90f, 0.90f }, new[] { 1f, 0.95f, 0.93f, 0.96f, 1.05f, 1.09f, 1.19f, 1.23f }, TestName = "Strength Gladiator against Wizard")]
    [TestCase(12, 8, false, new[] { 1f, 0.99f, 0.89f, 0.83f, 0.85f, 0.79f, 0.80f, 0.84f }, new[] { 1f, 1.10f, 1.10f, 1.05f, 1.10f, 1.10f, 1.10f, 1.10f }, new[] { 1f, 0.97f, 0.93f, 0.98f, 0.93f, 0.93f, 0.92f, 0.96f }, TestName = "Energy Gladiator against Elf")]
    public void PvpMatchupsContainTheClassAdjustments(byte attacker, byte defender, bool isPhysical, float[] factors, float[] adjustments, float[]? pairing)
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).GUID);
        var configuration = plugInConfiguration.GetConfiguration<MUnique.OpenMU.GameLogic.PvP.PvpClassBalanceConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        var points = configuration.Matchups.Where(p => p.CharacterClass == attacker && p.DefenderClass == defender).OrderBy(p => p.Stage).ToList();

        Assert.That(points.Select(p => p.Stage), Is.EqualTo(new[] { 300, 400, 500, 700, 1100, 1900, 3400, 5900 }));
        Assert.That(
            points.Select(p => isPhysical ? p.PhysicalDamageFactor : p.WizardryDamageFactor),
            Is.EqualTo(factors.Select((factor, i) => factor * adjustments[i] * (pairing?[i] ?? 1f))).Within(0.0017f), "both adjustments are rounded to three digits, and the pairing multiplies the first rounding by up to 2.2");
    }

    /// <summary>
    /// Tests that the update of the PvP class balance for all items replaces the factors of an existing classic database,
    /// which still has a table with fewer stages and other factors.
    /// </summary>
    [Test]
    public async Task PvpClassBalanceGearUpdateReplacesFactorsAsync()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).GUID);
        var oldConfiguration = new MUnique.OpenMU.GameLogic.PvP.PvpClassBalanceConfiguration { LevelsPerReset = 100 };
        oldConfiguration.Points.Add(new MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePoint { CharacterClass = 0, Stage = 900, PhysicalDamageFactor = 1.1f, WizardryDamageFactor = 1.1f });
        plugInConfiguration.SetConfiguration(oldConfiguration, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        plugInConfiguration.IsActive = false;

        var update = new ClassicPvpClassBalanceGearUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(update.DependsOn.Select(d => d.Key), Does.Contain(typeof(ClassicMultiShotUpdatePlugIn).GUID));
        this.AssertPvpClassBalance();
    }

    /// <summary>
    /// Tests that the weapon references of the PvP weapon factor are the damage of the excellent +13 weapons
    /// of the calibrated sets, so these weapons keep their full damage.
    /// </summary>
    /// <param name="group">The item group of the weapon.</param>
    /// <param name="number">The item number of the weapon.</param>
    /// <param name="expected">The expected weapon damage: the average physical damage, or 100 plus the staff rise.</param>
    [TestCase(0, 20, ClassicPvpClassBalance.KnightWeaponDamage)]
    [TestCase(4, 20, ClassicPvpClassBalance.ElfWeaponDamage)]
    [TestCase(0, 21, ClassicPvpClassBalance.GladiatorWeaponDamage)]
    [TestCase(5, 11, ClassicPvpClassBalance.StaffWeaponDamage)]
    public void PvpWeaponReferencesAreTheExcellentWeaponsAtTheHighestLevel(byte group, short number, float expected)
    {
        var definition = this._gameConfiguration.Items.Single(i => i.Group == group && i.Number == number);
        var item = this._context.CreateNew<Item>();
        item.Definition = definition;
        item.Level = ClassicContentRestriction.MaximumItemLevel;
        item.Durability = definition.Durability;
        item.ItemSlot = InventoryConstants.LeftHandSlot;
        var excellent = this._context.CreateNew<ItemOptionLink>();
        excellent.ItemOption = definition.PossibleItemOptions.SelectMany(o => o.PossibleOptions).First(o => o.OptionType == ItemOptionTypes.Excellent);
        item.ItemOptions.Add(excellent);

        using var attributes = new MUnique.OpenMU.AttributeSystem.AttributeSystem([], [], []);
        var powerUps = new ItemPowerUpFactory(NullLogger<ItemPowerUpFactory>.Instance, this._gameConfiguration).GetPowerUps(item, attributes).ToList();
        try
        {
            var damage = group == 5
                ? 100 + attributes[Stats.StaffRise]
                : (attributes[Stats.MinimumPhysBaseDmgByWeapon] + attributes[Stats.MaximumPhysBaseDmgByWeapon]) / 2;
            Assert.That(damage, Is.EqualTo(expected));
        }
        finally
        {
            powerUps.ForEach(powerUp => powerUp.Dispose());
        }
    }

    /// <summary>
    /// Tests that the warp into the Arena requires level 250.
    /// </summary>
    [Test]
    public void ArenaWarpRequiresLevel250()
    {
        this.AssertArenaWarpLevel();
    }

    /// <summary>
    /// Tests that the update raises the level requirement of the Arena warp on an existing classic database,
    /// which still has the original level 50.
    /// </summary>
    [Test]
    public async Task UpdateRaisesArenaWarpLevelAsync()
    {
        this._gameConfiguration.WarpList.Single(w => w.Gate?.Map?.Number == 6).LevelRequirement = 50;

        var update = new ClassicArenaWarpLevelUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertArenaWarpLevel();
    }

    /// <summary>
    /// Tests that all normal monsters on the hunting maps of the classic server respawn after 10 seconds,
    /// whatever their level, and that the mini bosses Ice Queen and Gorgon and the bosses keep their delays.
    /// </summary>
    [Test]
    public void AllMonstersRespawnAfter10Seconds()
    {
        var monsters = ClassicMonsterRespawn.GetMonsters(this._gameConfiguration).ToList();

        Assert.That(monsters, Has.Count.GreaterThan(50));
        Assert.That(monsters.Select(m => m.Number), Does.Contain((short)0).And.Contains((short)58).And.Contains((short)75));
        Assert.That(monsters.Where(m => m.RespawnDelay != TimeSpan.FromSeconds(10)).Select(m => m.Designation), Is.Empty);
        Assert.That(this._gameConfiguration.Monsters.Single(m => m.Number == 25).RespawnDelay, Is.GreaterThan(TimeSpan.FromSeconds(10)));
        Assert.That(this._gameConfiguration.Monsters.Single(m => m.Number == 18).RespawnDelay, Is.GreaterThan(TimeSpan.FromSeconds(10)));
        Assert.That(this._gameConfiguration.Monsters.Single(m => m.Number == 77).RespawnDelay, Is.EqualTo(TimeSpan.FromMinutes(240)));
    }

    /// <summary>
    /// Tests that the update sets the respawn delay of all normal monsters on an existing classic database,
    /// which still has different delays, and leaves the mini bosses and bosses alone.
    /// </summary>
    [Test]
    public async Task UpdateSetsRespawnOfAllMonstersAsync()
    {
        var monsters = ClassicMonsterRespawn.GetMonsters(this._gameConfiguration).ToList();
        monsters.ForEach(m => m.RespawnDelay = TimeSpan.FromSeconds(m.Number % 2 == 0 ? 8 : 30));
        var iceQueen = this._gameConfiguration.Monsters.Single(m => m.Number == 25);
        var iceQueenDelay = iceQueen.RespawnDelay;
        var hydra = this._gameConfiguration.Monsters.Single(m => m.Number == 49);
        var hydraDelay = hydra.RespawnDelay;

        var update = new ClassicAllMonstersRespawnUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(monsters.Select(m => m.RespawnDelay), Is.All.EqualTo(TimeSpan.FromSeconds(10)));
        Assert.That(iceQueen.RespawnDelay, Is.EqualTo(iceQueenDelay));
        Assert.That(hydra.RespawnDelay, Is.EqualTo(hydraDelay));
        Assert.That(update.IsMandatory, Is.True);
    }

    /// <summary>
    /// Tests that no monster of the classic server walks around without a target.
    /// </summary>
    [Test]
    public void MonstersStandStillWithoutTarget()
    {
        var monsters = this._gameConfiguration.Monsters.Where(m => m.ObjectKind == NpcObjectKind.Monster).ToList();

        Assert.That(monsters, Has.Count.GreaterThan(50));
        Assert.That(monsters.Where(m => m.MoveRange > 0).Select(m => m.Designation), Is.Empty);
    }

    /// <summary>
    /// Tests that the update limits the move range of all monsters on an existing classic database to one tile,
    /// and leaves monsters which stand still and the guards alone.
    /// </summary>
    [Test]
    public async Task UpdateLimitsMoveRangeOfMonstersAsync()
    {
        var monsters = this._gameConfiguration.Monsters.Where(m => m.ObjectKind == NpcObjectKind.Monster).ToList();
        monsters.ForEach(m => m.MoveRange = 3);
        monsters[0].MoveRange = 0;
        monsters[1].MoveRange = 50;
        var guard = this._gameConfiguration.Monsters.First(m => m.ObjectKind == NpcObjectKind.Guard);
        guard.MoveRange = 5;

        var update = new ClassicMonsterMoveRangeUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false); // A second time changes nothing.

        Assert.That(monsters[0].MoveRange, Is.Zero);
        Assert.That(monsters.Skip(1).Select(m => m.MoveRange), Is.All.EqualTo(1));
        Assert.That(guard.MoveRange, Is.EqualTo(5));
        Assert.That(update.IsMandatory, Is.True);
    }

    /// <summary>
    /// Tests that the later update lets all monsters of an existing classic database stand still, without changing
    /// how far they see and attack, and leaves the guards alone.
    /// </summary>
    [Test]
    public async Task UpdateLetsMonstersStandStillAsync()
    {
        var monsters = this._gameConfiguration.Monsters.Where(m => m.ObjectKind == NpcObjectKind.Monster).ToList();
        monsters.ForEach(m => m.MoveRange = 1);
        monsters[0].MoveRange = 3;
        var ranges = monsters.Select(m => (m.ViewRange, m.AttackRange, m.MoveDelay)).ToList();
        var guard = this._gameConfiguration.Monsters.First(m => m.ObjectKind == NpcObjectKind.Guard);
        guard.MoveRange = 5;

        var update = new ClassicMonstersStandStillUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false); // A second time changes nothing.

        Assert.That(monsters.Select(m => m.MoveRange), Is.All.Zero);
        Assert.That(monsters.Select(m => (m.ViewRange, m.AttackRange, m.MoveDelay)), Is.EqualTo(ranges));
        Assert.That(guard.MoveRange, Is.EqualTo(5));
        Assert.That(update.IsMandatory, Is.True);
    }

    /// <summary>
    /// Tests that Decay hits a square of 3 x 3 tiles around the aimed point, not 5 x 5.
    /// </summary>
    [Test]
    public void DecayHitsThreeByThreeTiles()
    {
        var decay = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.Decay);

        Assert.That(decay.AreaSkillSettings?.EffectRange, Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that the update shrinks the area of Decay on an existing classic database, which still has the
    /// original effect range of 2, and leaves Ice Storm alone.
    /// </summary>
    [Test]
    public async Task UpdateShrinksDecayAreaAsync()
    {
        var decay = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.Decay);
        decay.AreaSkillSettings!.EffectRange = 2;
        var iceStorm = this._gameConfiguration.Skills.Single(s => s.Number == (short)Skills.SkillNumber.IceStorm);
        var iceStormDiameter = iceStorm.AreaSkillSettings!.TargetAreaDiameter;

        var update = new ClassicDecayAreaUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(decay.AreaSkillSettings.EffectRange, Is.EqualTo(1));
        Assert.That(iceStorm.AreaSkillSettings.TargetAreaDiameter, Is.EqualTo(iceStormDiameter));
        Assert.That(update.IsMandatory, Is.True);
    }

    /// <summary>
    /// Tests that duels can start: the Duel Arena is active and the duel exit leads to an active map.
    /// </summary>
    [Test]
    public void DuelsAreEnabled()
    {
        this.AssertDuelsEnabled();
    }

    /// <summary>
    /// Tests that the update enables duels on an existing classic database which has the Duel Arena deactivated
    /// and the duel exit in the inactive Vulcanus.
    /// </summary>
    [Test]
    public async Task UpdateEnablesDuelsAsync()
    {
        var vulcanus = this._gameConfiguration.Maps.Single(m => m.Number == 63);
        this._gameConfiguration.Maps.Single(m => m.Number == 64).IsActive = false;
        this._gameConfiguration.DuelConfiguration!.Exit = vulcanus.ExitGates.First();

        var update = new ClassicDuelUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertDuelsEnabled();
    }

    /// <summary>Checks the identifiers used by persisted demo matches and the four stage positions.</summary>
    [Test]
    public async Task WeeklyOlympiadDemoDataAsync()
    {
        var account = (await this._context.GetAsync<Account>().ConfigureAwait(false)).Single(a => a.LoginName == "test400");
        Assert.That(account.GetId(), Is.EqualTo(new Guid("be436c11-1958-ea6f-2fa5-117bc477b0ff")));
        Assert.That(account.Characters.Single(c => c.Name == "test400Mg").Id, Is.EqualTo(new Guid("b328e369-b3ec-0f2a-8f86-6ebda3e3143b")));
        var map = new GameMap(this._gameConfiguration.Maps.Single(m => m.Number == 0), TimeSpan.FromMinutes(1), 8);
        var outfits = account.Characters.ToDictionary(c => GameLogic.PvP.OlympiadSeason.GetFamily(c.CharacterClass!).Number, c => new GameLogic.PvP.OlympiadOutfit(c));
        await GameLogic.PvP.OlympiadStatue.PlaceAsync(map, this._gameConfiguration, outfits).ConfigureAwait(false);
        var statues = map.GetNpcsInRange(new(141, 128), 10).OfType<GameLogic.PvP.OlympiadStatue>().ToArray();
        Assert.That(statues.All(s => !map.Terrain.WalkMap[s.Position.X, s.Position.Y]), Is.True);
        Assert.That(statues.Select(s => s.Family.Number), Is.EquivalentTo(new byte[] { 3, 7, 11, 13 }));
        Assert.That(statues.Select(s => ((int)s.Position.X, (int)s.Position.Y)), Is.EquivalentTo(new[] { (139, 126), (142, 126), (139, 129), (142, 129) }));
    }

    /// <summary>
    /// Tests Classic initialization, upgrade and repeated application of the weekly Olympiad.
    /// </summary>
    [Test]
    public async Task WeeklyOlympiadAsync()
    {
        var key = typeof(MUnique.OpenMU.GameLogic.PvP.OlympiadPlugIn).GUID;
        var configs = this._gameConfiguration.PlugInConfigurations;
        var initial = configs.Single(c => c.TypeId == key);
        Assert.That(initial.IsActive, Is.True);
        Assert.That(this._gameConfiguration.Monsters.Any(m => m.Number == 380), Is.True);
        Assert.That(this._gameConfiguration.MagicEffects.Any(e => e.Number == 43), Is.False);
        var coinId = MUnique.OpenMU.GameLogic.PvP.OlympiadPlugIn.Coins.Id;
        var coins = this._gameConfiguration.Attributes.Single(a => a.Id == coinId);
        foreach (var characterClass in this._gameConfiguration.CharacterClasses)
        {
            characterClass.StatAttributes.Remove(characterClass.StatAttributes.Single(a => a.Attribute == coins));
        }

        this._gameConfiguration.Attributes.Remove(coins);
        configs.Remove(initial);
        var update = new ClassicOlympiadUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var repaired = configs.Single(c => c.TypeId == key);
        Assert.That(repaired.IsActive, Is.True);
        Assert.That(repaired.CustomConfiguration, Is.EqualTo(initial.CustomConfiguration));
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(configs.Single(c => c.TypeId == key), Is.SameAs(repaired));
        foreach (var characterClass in this._gameConfiguration.CharacterClasses)
        {
            Assert.That(characterClass.StatAttributes.Count(a => a.Attribute?.Id == coinId), Is.EqualTo(1));
        }
    }

    /// <summary>The Legend status exists in fresh classic data without a configured effect of its aura, and existing data gets it by the update.</summary>
    [Test]
    public async Task LegendStatusAsync()
    {
        var key = typeof(MUnique.OpenMU.GameLogic.Legend.LegendPlugIn).GUID;
        var statusId = MUnique.OpenMU.GameLogic.Legend.LegendPlugIn.Status.Id;
        var configs = this._gameConfiguration.PlugInConfigurations;
        var initial = configs.Single(c => c.TypeId == key);
        Assert.That(initial.IsActive, Is.True);
        Assert.That(this._gameConfiguration.MagicEffects.Any(e => e.Number == MUnique.OpenMU.GameLogic.Legend.LegendPlugIn.AuraNumber), Is.False);
        this._gameConfiguration.Attributes.Remove(this._gameConfiguration.Attributes.Single(a => a.Id == statusId));
        configs.Remove(initial);

        var update = new ClassicLegendUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var repaired = configs.Single(c => c.TypeId == key);
        Assert.That(repaired.IsActive, Is.True);
        Assert.That(repaired.CustomConfiguration, Is.EqualTo(initial.CustomConfiguration));

        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(configs.Single(c => c.TypeId == key), Is.SameAs(repaired));
        Assert.That(this._gameConfiguration.Attributes.Count(a => a.Id == statusId), Is.EqualTo(1));
    }

    /// <summary>The PvE buff exists in fresh classic data, existing data gets it by the update, and changed factors are kept.</summary>
    [Test]
    public async Task PveBuffAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var key = typeof(PveBuffPlugIn).GUID;
        var statusId = PveBuffPlugIn.Status.Id;
        var configs = this._gameConfiguration.PlugInConfigurations;
        var initial = configs.Single(c => c.TypeId == key);
        Assert.That(initial.IsActive, Is.True);
        var factors = initial.GetConfiguration<PveBuffConfiguration>(referenceHandler)!;
        Assert.That((factors.DealtDamageFactor, factors.TakenDamageFactor, factors.DefenseFactor), Is.EqualTo((2.0f, 0.8f, 2.0f)));
        Assert.That(this._gameConfiguration.MagicEffects.Any(e => e.Number == PveBuffPlugIn.EffectNumber), Is.False, "The number is free for the icon.");
        this._gameConfiguration.Attributes.Remove(this._gameConfiguration.Attributes.Single(a => a.Id == statusId));
        configs.Remove(initial);

        var update = new ClassicPveBuffUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var repaired = configs.Single(c => c.TypeId == key);
        Assert.That(repaired.IsActive, Is.True);
        Assert.That(repaired.CustomConfiguration, Is.EqualTo(initial.CustomConfiguration));

        repaired.SetConfiguration(new PveBuffConfiguration { DealtDamageFactor = 1.1f }, referenceHandler);
        var changed = repaired.CustomConfiguration;
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(configs.Single(c => c.TypeId == key), Is.SameAs(repaired));
        Assert.That(repaired.CustomConfiguration, Is.EqualTo(changed));
        Assert.That(this._gameConfiguration.Attributes.Count(a => a.Id == statusId), Is.EqualTo(1));
    }

    /// <summary>The update raises the previous factor of the dealt damage, and keeps one which was changed by hand.</summary>
    /// <param name="dealt">The factor before the update.</param>
    /// <param name="expected">The factor after it.</param>
    [TestCase(1.2f, 2.0f)]
    [TestCase(1.3f, 1.3f)]
    public async Task PveBuffDamageUpdateAsync(float dealt, float expected)
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(PveBuffPlugIn).GUID);
        plugIn.SetConfiguration(new PveBuffConfiguration { DealtDamageFactor = dealt, TakenDamageFactor = 0.7f }, referenceHandler);

        await new ClassicPveBuffDamageUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var factors = plugIn.GetConfiguration<PveBuffConfiguration>(referenceHandler)!;
        Assert.That((factors.DealtDamageFactor, factors.TakenDamageFactor), Is.EqualTo((expected, 0.7f)));
    }

    /// <summary>A character can carry 10 billion zen in fresh classic data, existing data gets the limit by the update, and a changed one is kept.</summary>
    /// <param name="limit">The limit before the update.</param>
    /// <param name="expected">The limit after it.</param>
    [TestCase(int.MaxValue, 10_000_000_000)]
    [TestCase(2_000_000_000, 2_000_000_000)]
    public async Task MoneyLimitAsync(long limit, long expected)
    {
        Assert.That(this._gameConfiguration.MaximumInventoryMoney, Is.EqualTo(10_000_000_000));
        Assert.That(this._gameConfiguration.MaximumVaultMoney, Is.EqualTo(int.MaxValue));

        this._gameConfiguration.MaximumInventoryMoney = limit;
        await new ClassicMoneyLimitUpdatePlugIn().ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.MaximumInventoryMoney, Is.EqualTo(expected));
        this._gameConfiguration.MaximumInventoryMoney = 10_000_000_000;
    }

    /// <summary>The return to the hunting grounds exists in fresh classic data, tells players about it, and existing data gets it by the update.</summary>
    [Test]
    public async Task FarmReturnAsync()
    {
        var key = typeof(MUnique.OpenMU.GameLogic.FarmReturn.FarmReturnPlugIn).GUID;
        var statusId = MUnique.OpenMU.GameLogic.FarmReturn.FarmReturnPlugIn.Status.Id;
        var configs = this._gameConfiguration.PlugInConfigurations;
        var initial = configs.Single(c => c.TypeId == key);
        Assert.That(initial.IsActive, Is.True);
        Assert.That(initial.GetConfiguration<MUnique.OpenMU.GameLogic.FarmReturn.FarmReturnConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.ShowHint, Is.True);
        this._gameConfiguration.Attributes.Remove(this._gameConfiguration.Attributes.Single(a => a.Id == statusId));
        configs.Remove(initial);

        var update = new ClassicFarmReturnUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var repaired = configs.Single(c => c.TypeId == key);
        Assert.That(repaired.IsActive, Is.True);
        Assert.That(repaired.CustomConfiguration, Is.EqualTo(initial.CustomConfiguration));

        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(configs.Single(c => c.TypeId == key), Is.SameAs(repaired));
        Assert.That(this._gameConfiguration.Attributes.Count(a => a.Id == statusId), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that area skills hit (enemy) players.
    /// </summary>
    [Test]
    public void AreaSkillsHitPlayers()
    {
        Assert.That(this._gameConfiguration.AreaSkillHitsPlayer, Is.True);
    }

    /// <summary>
    /// Tests that the update lets area skills hit players on an existing classic database.
    /// </summary>
    [Test]
    public async Task UpdateLetsAreaSkillsHitPlayersAsync()
    {
        this._gameConfiguration.AreaSkillHitsPlayer = false;

        var update = new ClassicAreaSkillPvpUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.AreaSkillHitsPlayer, Is.True);
    }

    /// <summary>
    /// Tests that the monsters of the normal maps drop the Jewel of Guardian, which is needed for the Life Stone.
    /// </summary>
    [Test]
    public void JewelOfGuardianDropsOnNormalMaps()
    {
        this.AssertJewelOfGuardianDrop();
    }

    /// <summary>
    /// Tests that the update adds the Jewel of Guardian drop to an existing classic database which doesn't have it yet,
    /// and that applying it again doesn't add a second drop group.
    /// </summary>
    [Test]
    public async Task UpdateAddsJewelOfGuardianDropAsync()
    {
        var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicCastleSiege.GetJewelOfGuardianDropId());
        this._gameConfiguration.DropItemGroups.Remove(dropGroup);
        foreach (var map in this._gameConfiguration.Maps)
        {
            map.DropItemGroups.Remove(dropGroup);
        }

        var update = new ClassicJewelOfGuardianDropUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertJewelOfGuardianDrop();
    }

    /// <summary>
    /// Tests that all plugins of the Castle Siege are active, including the internal packet handlers of the game server
    /// like the group handler of the Castle Siege packets (C1 B2), and that the suppliers of the Valley of Loren are active.
    /// </summary>
    [Test]
    public void CastleSiegePlugInsAndSuppliersAreActive()
    {
        this.AssertCastleSiegePlugInsAndSuppliersAreActive();
    }

    /// <summary>
    /// Tests that the update activates the plugins of the Castle Siege and the suppliers on an existing classic database
    /// where they are inactive, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateActivatesCastleSiegePlugInsAndSuppliersAsync()
    {
        var typeIds = ClassicPlugInDefaults.GetCastleSiegePlugInTypes().Select(t => t.GUID).ToHashSet();
        foreach (var plugIn in this._gameConfiguration.PlugInConfigurations.Where(c => typeIds.Contains(c.TypeId)))
        {
            plugIn.IsActive = false;
        }

        foreach (var supplier in this._gameConfiguration.Monsters.Where(m => ClassicCastleSiege.SupplierNumbers.Contains(m.Number)))
        {
            supplier.IsActive = false;
        }

        var update = new ClassicCastleSiegePlugInsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertCastleSiegePlugInsAndSuppliersAreActive();
    }

    /// <summary>
    /// Tests that every party member gains the experience of a solo kill.
    /// </summary>
    [Test]
    public void PartySoloExperienceIsActive()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PartySoloExperiencePlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
    }

    /// <summary>
    /// Tests that the update activates the solo experience in a party on an existing classic database
    /// which doesn't have the plugin configuration yet, and that applying it again doesn't add a second one.
    /// </summary>
    [Test]
    public async Task UpdateActivatesPartySoloExperienceAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.PartySoloExperiencePlugIn).GUID;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));

        var update = new ClassicPartySoloExperienceUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).IsActive, Is.True);
    }

    /// <summary>
    /// Tests that the VIP accounts gain 1.5 times the experience on every game server.
    /// </summary>
    [Test]
    public void VipExperienceIsActive()
    {
        this.AssertVipExperience();
    }

    /// <summary>
    /// Tests that the update gives the VIP accounts of an existing classic database their experience bonus on every server
    /// and takes the bonus of the VIP server away, and that applying it again changes nothing.
    /// </summary>
    /// <param name="hasInactivePlugIn">
    /// Whether the plugin configuration exists already, but inactive, as the server creates it for a new plugin which is disabled by default.
    /// </param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task UpdateGivesVipExperienceOnEveryServerAsync(bool hasInactivePlugIn)
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.VipExperiencePlugIn).GUID);
        if (hasInactivePlugIn)
        {
            plugIn.IsActive = false;
            plugIn.CustomConfiguration = null;
        }
        else
        {
            this._gameConfiguration.PlugInConfigurations.Remove(plugIn);
        }

        var vipServer = (await this._context.GetAsync<GameServerDefinition>().ConfigureAwait(false)).Single(s => s.ServerID == ClassicGameServers.VipServerId);
        vipServer.ExperienceRate = 1.5f;

        var update = new ClassicVipExperienceUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertVipExperience();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertVipExperience();

        var servers = (await this._context.GetAsync<GameServerDefinition>().ConfigureAwait(false)).ToList();
        Assert.That(servers.Select(s => s.ExperienceRate), Is.All.EqualTo(1.0f));
        Assert.That(vipServer.JoinRequirements.Select(r => (r.Attribute?.Id, r.MinimumValue)), Is.EqualTo(new[] { ((Guid?)Stats.IsVip.Id, 1) }), "only VIP accounts can still join the VIP server");
    }

    /// <summary>
    /// Tests that the update replaces the former absolute experience rates by resets (540 at zero resets)
    /// by the relative ones, and that it keeps a configuration which was changed by hand.
    /// </summary>
    [Test]
    public async Task UpdateReplacesAbsoluteResetExperienceRatesAsync()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetExperienceRatePlugIn).GUID);
        var absolute = new MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration();
        absolute.Tiers.Add(new() { MinimumResetCount = 0, Multiplier = 540 });
        absolute.Tiers.Add(new() { MinimumResetCount = 5, Multiplier = 432 });
        plugIn.SetConfiguration(absolute, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());

        var update = new ClassicRelativeResetExperienceRatesUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(configuration.GetMultiplier(0), Is.EqualTo(3));
        Assert.That(configuration.GetMultiplier(5), Is.EqualTo(1.6f));

        var custom = new MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration();
        custom.Tiers.Add(new() { MinimumResetCount = 0, Multiplier = 7 });
        plugIn.SetConfiguration(custom, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!.GetMultiplier(0), Is.EqualTo(7));

        // The tests share the data, so the default is restored for the other tests.
        plugIn.SetConfiguration(MUnique.OpenMU.GameLogic.Resets.ResetExperienceRateConfiguration.CreateDefault(), new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
    }

    /// <summary>
    /// Tests that the classic reset configuration gives 500 points per reset count: 500 after the first reset,
    /// 1000 after the second and 1500 after the third one.
    /// </summary>
    /// <param name="currentResetCount">The reset count before the reset.</param>
    /// <param name="expectedPoints">The expected points after the reset.</param>
    [TestCase(0, 500)]
    [TestCase(1, 1000)]
    [TestCase(2, 1500)]
    [TestCase(54, 27500)]
    public void ResetPointsRiseBy500PerReset(int currentResetCount, int expectedPoints)
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetFeaturePlugIn).GUID);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;

        var progression = MUnique.OpenMU.GameLogic.Resets.ResetProgressionCalculator.Calculate(currentResetCount, 0, configuration);

        Assert.That(configuration.ReplacePointsPerReset, Is.True);
        Assert.That(progression.TotalPointsAfterReset, Is.EqualTo(expectedPoints));
    }

    /// <summary>
    /// Tests that the update replaces the former tiered reset points (2000, 1500, 1000) by 500 points per reset count,
    /// keeps the other reset settings, and keeps points which were changed by hand.
    /// </summary>
    [Test]
    public async Task UpdateReplacesTieredResetPointsAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.ResetFeaturePlugIn).GUID);
        var former = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetConfiguration>(referenceHandler)!;
        former.MultiplyPointsByResetCount = false;
        former.PointsPerReset = 1000;
        former.RequiredLevel = 360;
        former.PointsTiers.Add(new() { MinimumResetCount = 1, PointsGranted = 2000 });
        former.PointsTiers.Add(new() { MinimumResetCount = 2, PointsGranted = 1500 });
        former.PointsTiers.Add(new() { MinimumResetCount = 5, PointsGranted = 1000 });
        plugIn.SetConfiguration(former, referenceHandler);

        var update = new ClassicResetPointsPerResetCountUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var updated = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetConfiguration>(referenceHandler)!;
        Assert.That(updated.PointsTiers, Is.Empty);
        Assert.That(updated.RequiredLevel, Is.EqualTo(360));
        Assert.That(MUnique.OpenMU.GameLogic.Resets.ResetProgressionCalculator.Calculate(2, 0, updated).TotalPointsAfterReset, Is.EqualTo(1500));

        var custom = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetConfiguration>(referenceHandler)!;
        custom.PointsTiers.Add(new() { MinimumResetCount = 1, PointsGranted = 700 });
        plugIn.SetConfiguration(custom, referenceHandler);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        Assert.That(plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.ResetConfiguration>(referenceHandler)!.PointsTiers, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Tests that the PvP plugin is active with two spots on each of the eight classic maps and a spot around each
    /// field boss, and that the PvP attributes are stat attributes of all classes, so that they are persisted.
    /// </summary>
    [Test]
    public void PvpSpotsAreActiveAndConfigured()
    {
        var pvp = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpSpotsPlugIn).GUID);
        Assert.That(pvp.IsActive, Is.True);
        var spots = MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic.ClassicPvpSpots.Create(this._gameConfiguration).ToList();
        foreach (var spot in spots)
        {
            TestContext.Out.WriteLine(spot);
        }

        Assert.That(spots, Has.Count.EqualTo(22));
        Assert.That(spots.Where(s => s.Name.EndsWith(" 1") || s.Name.EndsWith(" 2")).GroupBy(s => s.MapNumber).Select(g => g.Count()), Is.All.EqualTo(2));
        foreach (var boss in ClassicBosses.Bosses)
        {
            var map = this._gameConfiguration.Maps.Single(m => m.Number == boss.MapNumber && m.Discriminator == 0);
            foreach (var spawn in map.MonsterSpawns.Where(s => s.MonsterDefinition?.Number == boss.MonsterNumber && s.SpawnTrigger == SpawnTrigger.Automatic))
            {
                Assert.That(
                    spots.Any(s => s.MapNumber == boss.MapNumber && s.X1 <= spawn.X1 && spawn.X2 <= s.X2 && s.Y1 <= spawn.Y1 && spawn.Y2 <= s.Y2),
                    Is.True,
                    $"{boss.Name} at {spawn.X1}/{spawn.Y1} is in a PvP spot");
            }
        }
        foreach (var characterClass in this._gameConfiguration.CharacterClasses)
        {
            foreach (var attribute in MUnique.OpenMU.GameLogic.PvP.PvpStats.All)
            {
                Assert.That(characterClass.StatAttributes.Any(a => a.Attribute == attribute), Is.True, $"{characterClass.Name}: {attribute.Designation}");
            }
        }
    }

    /// <summary>
    /// Tests that the Devil Square and the Blood Castle have free tiers (six and seven), which are entered in instances per party,
    /// with double experience, and that the events are active, but not the hunting rewards.
    /// </summary>
    [Test]
    public void EventsAreConfigured()
    {
        AssertInstancedEvents(this._gameConfiguration);
        AssertChaosCastle(this._gameConfiguration);

        foreach (var plugInType in new[] { typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartPlugIn), typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartPlugIn), typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.GoldenInvasionPlugIn), typeof(MUnique.OpenMU.GameLogic.MiniGames.Medals.MiniGameMedalsPlugIn), typeof(MUnique.OpenMU.GameLogic.ItemExchange.ItemExchangeChatCommandPlugIn), typeof(MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamPlugIn), typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.ChaosCastleStartPlugIn), typeof(MUnique.OpenMU.GameLogic.MiniGames.JoinChaosCastleChatCommandPlugIn) })
        {
            Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == plugInType.GUID).IsActive, Is.True, plugInType.Name);
        }

        foreach (var plugInType in new[] { typeof(MUnique.OpenMU.GameLogic.HuntingRewards.HuntingJewelPlugIn), typeof(MUnique.OpenMU.GameLogic.HuntingRewards.HuntingPointsPlugIn), typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.RedDragonInvasionPlugIn), typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.WhiteWizardInvasionPlugIn), typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.HappyHourPlugIn) })
        {
            Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == plugInType.GUID).IsActive, Is.False, plugInType.Name);
        }

    }

    /// <summary>
    /// Tests that the active tiers of the Devil Square, the Blood Castle and the Chaos Castle have active monsters to fight.
    /// </summary>
    [Test]
    public void EveryEventTierHasActiveMonsters()
    {
        foreach (var definition in this._gameConfiguration.MiniGameDefinitions.Where(d => d.Type is MiniGameType.DevilSquare or MiniGameType.BloodCastle or MiniGameType.ChaosCastle && d.IsActive))
        {
            var map = definition.Entrance!.Map!;
            var monsters = map.MonsterSpawns
                .Where(s => s.SpawnTrigger is SpawnTrigger.OnceAtEventStart or SpawnTrigger.AutomaticDuringEvent or SpawnTrigger.AutomaticDuringWave or SpawnTrigger.OnceAtWaveStart or SpawnTrigger.ManuallyForEvent)
                .Where(s => s.MonsterDefinition is { IsActive: true, ObjectKind: NpcObjectKind.Monster })
                .ToList();
            Assert.That(map.IsActive, Is.True, definition.Name.ToString());
            Assert.That(monsters, Is.Not.Empty, definition.Name.ToString());
        }
    }

    /// <summary>
    /// Tests that the update replaces the former nightly events on an existing classic database,
    /// and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateConfiguresInstancedEventsAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        foreach (var definition in this._gameConfiguration.MiniGameDefinitions.Where(d => d.Type is MiniGameType.DevilSquare or MiniGameType.BloodCastle))
        {
            // The state of the former nightly events: one shared room for all levels.
            definition.IsActive = definition.GameLevel == 4;
            definition.MapCreationPolicy = MiniGameMapCreationPolicy.Shared;
            definition.MaximumPlayerCount = 10;
            definition.MinimumCharacterLevel = 10;
            definition.MaximumCharacterLevel = 400;
        }

        var devilSquare = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartPlugIn).GUID);
        var formerConfiguration = MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartConfiguration.Default;
        formerConfiguration.Timetable = [new TimeOnly(21, 0)];
        devilSquare.SetConfiguration(formerConfiguration, referenceHandler);
        var characterClass = this._gameConfiguration.CharacterClasses.First();
        foreach (var statAttribute in characterClass.StatAttributes.Where(a => MUnique.OpenMU.GameLogic.MiniGames.MiniGameEntryStats.All.Contains(a.Attribute)).ToList())
        {
            characterClass.StatAttributes.Remove(statAttribute);
        }

        var update = new ClassicInstancedEventsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertInstancedEvents(this._gameConfiguration);
        foreach (var attribute in MUnique.OpenMU.GameLogic.MiniGames.MiniGameEntryStats.All)
        {
            Assert.That(this._gameConfiguration.Attributes.Count(a => a == attribute), Is.EqualTo(1), attribute.Designation);
        }
    }

    /// <summary>
    /// Tests that the update activates the Chaos Castle on an existing classic database,
    /// and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateActivatesChaosCastleAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var jewelOfCreation = this._gameConfiguration.Items.Single(i => i is { Group: 14, Number: 22 });
        foreach (var definition in this._gameConfiguration.MiniGameDefinitions.Where(d => d.Type == MiniGameType.ChaosCastle))
        {
            // The state of the Season 6 data: a ticket, an entrance fee and other level ranges.
            definition.TicketItem = this._gameConfiguration.Items.Single(i => i is { Group: 13, Number: 29 });
            definition.EntranceFee = 25000;
            definition.MinimumCharacterLevel = 15;
            definition.MaximumCharacterLevel = 49;
            definition.MinimumSpecialCharacterLevel = 15;
            definition.MaximumSpecialCharacterLevel = 29;
            if (definition.Rewards.Select(r => r.ItemReward).OfType<DropItemGroup>().FirstOrDefault() is { } rewardGroup
                && !rewardGroup.PossibleItems.Contains(jewelOfCreation))
            {
                rewardGroup.PossibleItems.Add(jewelOfCreation);
            }
        }

        var chaosCastle = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.ChaosCastleStartPlugIn).GUID);
        chaosCastle.IsActive = false;
        chaosCastle.SetConfiguration(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.ChaosCastleStartConfiguration.Default, referenceHandler);
        var entryDay = MUnique.OpenMU.GameLogic.MiniGames.MiniGameEntryStats.ChaosCastleEntryDay;
        foreach (var characterClass in this._gameConfiguration.CharacterClasses)
        {
            foreach (var statAttribute in characterClass.StatAttributes.Where(a => a.Attribute == entryDay).ToList())
            {
                characterClass.StatAttributes.Remove(statAttribute);
            }
        }

        // The update is not installed yet, so it configures everything.
        var update = new ClassicChaosCastleUpdatePlugIn();
        var installed = (await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false)).Single(e => e.Key == update.Key);
        await this._context.DeleteAsync(installed).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertChaosCastle(this._gameConfiguration);
        Assert.That(this._gameConfiguration.Attributes.Count(a => a == entryDay), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that version 2 of the update only removes the ancient rewards of a database with version 1,
    /// keeps the settings of the owner, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateRemovesAncientRewardsOfChaosCastleAsync()
    {
        var definitions = this._gameConfiguration.MiniGameDefinitions.Where(d => d.Type == MiniGameType.ChaosCastle).ToList();
        var rewardCounts = definitions.Select(d => d.Rewards.Count).ToList();
        var dropGroupCount = this._gameConfiguration.DropItemGroups.Count;
        foreach (var definition in definitions.Where(d => d.GameLevel > 1))
        {
            // The state of version 1: the ancient rewards of the Season 6 data were kept.
            var dropGroup = this._context.CreateNew<DropItemGroup>();
            dropGroup.ItemType = SpecialItemType.Ancient;
            dropGroup.Chance = 0.1 * definition.GameLevel;
            this._gameConfiguration.DropItemGroups.Add(dropGroup);
            var reward = this._context.CreateNew<MiniGameReward>();
            reward.ItemReward = dropGroup;
            reward.RewardAmount = 1;
            reward.RewardType = MiniGameRewardType.ItemDrop;
            reward.RequiredSuccess = MiniGameSuccessFlags.Winner | MiniGameSuccessFlags.Alive;
            definition.Rewards.Add(reward);
        }

        var update = new ClassicChaosCastleUpdatePlugIn();
        var entry = (await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false)).Single(e => e.Key == update.Key);
        entry.Version = 1;
        var originalMaximumLevel = definitions[0].MaximumCharacterLevel;
        definitions[0].MaximumCharacterLevel = 77;
        try
        {
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

            Assert.That(entry.Version, Is.EqualTo(2));
            Assert.That(definitions.Select(d => d.Rewards.Count), Is.EqualTo(rewardCounts));
            Assert.That(this._gameConfiguration.DropItemGroups, Has.Count.EqualTo(dropGroupCount));
            Assert.That(definitions[0].MaximumCharacterLevel, Is.EqualTo(77));
            AssertNoAncientRewards(this._gameConfiguration);
        }
        finally
        {
            definitions[0].MaximumCharacterLevel = originalMaximumLevel;
        }
    }

    private async ValueTask<ConfigurationUpdate> SetInstalledBossesVersionAsync(ClassicBossesUpdatePlugIn update, int version)
    {
        var updates = await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false);
        var entry = updates.FirstOrDefault(u => u.Key == update.Key) ?? this._context.CreateNew<ConfigurationUpdate>();
        entry.Key = update.Key;
        entry.Version = version;
        return entry;
    }

    private void AssertVipExperience()
    {
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.VipExperiencePlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.VipExperienceConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(configuration?.Multiplier, Is.EqualTo(1.5f));
    }

    private static void AssertNoAncientRewards(GameConfiguration gameConfiguration)
    {
        foreach (var definition in gameConfiguration.MiniGameDefinitions)
        {
            Assert.That(definition.Rewards.Any(r => r.ItemReward?.ItemType == SpecialItemType.Ancient), Is.False, definition.Name.ToString());
        }

        Assert.That(gameConfiguration.DropItemGroups.Any(g => g.ItemType == SpecialItemType.Ancient), Is.False);
    }

    private static void AssertChaosCastle(GameConfiguration gameConfiguration)
    {
        AssertNoAncientRewards(gameConfiguration);
        var definitions = gameConfiguration.MiniGameDefinitions.Where(d => d.Type == MiniGameType.ChaosCastle).ToList();
        var active = definitions.Where(d => d.IsActive).OrderBy(d => d.GameLevel).ToList();
        Assert.That(active.Select(d => (int)d.GameLevel), Is.EqualTo(Enumerable.Range(1, 6)));
        Assert.That(definitions.Single(d => d.GameLevel == 7).IsActive, Is.False);
        foreach (var definition in active)
        {
            var (minimumLevel, maximumLevel) = ClassicEvents.ChaosCastleTierLevels[definition.GameLevel - 1];
            Assert.That(definition.TicketItem, Is.Null);
            Assert.That(definition.EntranceFee, Is.Zero);
            Assert.That(definition.MinimumCharacterLevel, Is.EqualTo(minimumLevel));
            Assert.That(definition.MaximumCharacterLevel, Is.EqualTo(maximumLevel));
            Assert.That(definition.MinimumSpecialCharacterLevel, Is.EqualTo(minimumLevel));
            Assert.That(definition.MaximumSpecialCharacterLevel, Is.EqualTo(maximumLevel));
            Assert.That(definition.MapCreationPolicy, Is.EqualTo(MiniGameMapCreationPolicy.Shared));
            Assert.That(definition.AllowParty, Is.False);
            Assert.That(definition.EnterDuration, Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(definition.Rewards.Select(r => r.ItemReward).OfType<DropItemGroup>().SelectMany(g => g.PossibleItems).Any(i => i is { Group: 14, Number: 22 }), Is.False, definition.Name.ToString());
        }

        Assert.That(ClassicEvents.ChaosCastleTierLevels[0], Is.EqualTo((10, 60)));
        Assert.That(ClassicEvents.ChaosCastleTierLevels[^1].Maximum, Is.EqualTo(400));

        var plugIn = gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.ChaosCastleStartPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var configuration = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.ChaosCastleStartConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(configuration.Timetable, Is.EqualTo(new[] { 2, 5, 8, 11, 14, 17, 20, 23 }.Select(hour => new TimeOnly(hour, 0))));
        Assert.That(plugIn.CustomConfiguration, Does.Contain("Chaos Castle is open for {0} minute(s)! Join with /joincc"));
        Assert.That(plugIn.CustomConfiguration, Does.Contain("Chaos Castle opens in {0} minute(s)! Join with /joincc"));
        Assert.That(configuration.AnnouncementLeadTimes, Is.EqualTo(new[] { TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2) }));

        foreach (var characterClass in gameConfiguration.CharacterClasses)
        {
            Assert.That(characterClass.StatAttributes.Count(a => a.Attribute == MUnique.OpenMU.GameLogic.MiniGames.MiniGameEntryStats.ChaosCastleEntryDay), Is.EqualTo(1), characterClass.Name.ToString());
        }
    }

    private static void AssertInstancedEvents(GameConfiguration gameConfiguration)
    {
        foreach (var (type, tierLevels) in new[] { (MiniGameType.DevilSquare, ClassicEvents.DevilSquareTierLevels), (MiniGameType.BloodCastle, ClassicEvents.BloodCastleTierLevels) })
        {
            var active = gameConfiguration.MiniGameDefinitions.Where(d => d.Type == type && d.IsActive).OrderBy(d => d.GameLevel).ToList();
            Assert.That(active.Select(d => (int)d.GameLevel), Is.EqualTo(Enumerable.Range(1, tierLevels.Count)), type.ToString());
            Assert.That(tierLevels[0], Is.EqualTo((10, 60)));
            Assert.That(tierLevels[^1].Maximum, Is.EqualTo(400));
            foreach (var definition in active)
            {
                var (minimumLevel, maximumLevel) = tierLevels[definition.GameLevel - 1];
                Assert.That(definition.TicketItem, Is.Null);
                Assert.That(definition.FreeTicketItem, Is.Null);
                Assert.That(definition.RequiresMasterClass, Is.False);
                Assert.That(definition.MinimumCharacterLevel, Is.EqualTo(minimumLevel));
                Assert.That(definition.MaximumCharacterLevel, Is.EqualTo(maximumLevel));
                Assert.That(definition.MinimumPlayerCount, Is.EqualTo(1));
                Assert.That(definition.MaximumPlayerCount, Is.EqualTo(ClassicEvents.MaximumPlayersPerRoom));
                Assert.That(definition.MapCreationPolicy, Is.EqualTo(MiniGameMapCreationPolicy.OnePerParty));
                Assert.That(definition.Entrance!.Map!.ExpMultiplier, Is.EqualTo(2));
            }
        }

        Assert.That(ClassicEvents.BloodCastleTierLevels, Has.Count.EqualTo(7));
        Assert.That(ClassicEvents.DevilSquareTierLevels, Has.Count.EqualTo(6));

        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var devilSquare = gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartPlugIn).GUID)
            .GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartConfiguration>(referenceHandler)!;
        var bloodCastle = gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartPlugIn).GUID)
            .GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartConfiguration>(referenceHandler)!;
        // The localized strings are only deserialized with the converter which the server registers, so the raw configuration is checked.
        Assert.That(gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.DevilSquareStartPlugIn).GUID).CustomConfiguration, Does.Contain("Devil Square opens in {0} minute(s)! Join with /joinds"));
        Assert.That(gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.BloodCastleStartPlugIn).GUID).CustomConfiguration, Does.Contain("Blood Castle opens in {0} minute(s)! Join with /joinbc"));
        Assert.That(devilSquare.Timetable, Is.EqualTo(new[] { 0, 3, 6, 9, 12, 15, 18, 21 }.Select(hour => new TimeOnly(hour, 0))));
        Assert.That(bloodCastle.Timetable, Is.EqualTo(new[] { 1, 4, 7, 10, 13, 16, 19, 22 }.Select(hour => new TimeOnly(hour, 0))));
        foreach (var configuration in new MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.InstancedMiniGameStartConfiguration[] { devilSquare, bloodCastle })
        {
            Assert.That(configuration.IsSharedPerTier, Is.True);
            Assert.That(configuration.EntranceDuration, Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(configuration.GameDuration, Is.EqualTo(TimeSpan.FromMinutes(15)));
            Assert.That(configuration.AnnouncementLeadTimes, Is.EqualTo(new[] { TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2) }));
            Assert.That(configuration.PartySizeScalings.Select(p => p.MonsterCountFactor), Is.EqualTo(configuration == devilSquare ? new[] { 0.6, 0.8, 1.0, 1.0, 1.0 } : new[] { 0.6, 0.8, 1.0, 1.15, 1.3 }));
            Assert.That(configuration.PartySizeScalings.Select(p => p.MonsterHealthFactor), Is.EqualTo(new[] { 0.7, 0.85, 1.0, 1.1, 1.2 }));
            Assert.That(configuration.PartySizeScalings.Select(p => p.RewardFactor), Is.EqualTo(new[] { 1.5, 1.2, 1.0, 0.9, 0.85 }));
        }

        foreach (var characterClass in gameConfiguration.CharacterClasses)
        {
            foreach (var attribute in MUnique.OpenMU.GameLogic.MiniGames.MiniGameEntryStats.All)
            {
                Assert.That(characterClass.StatAttributes.Count(a => a.Attribute == attribute), Is.EqualTo(1), $"{characterClass.Name}: {attribute.Designation}");
            }
        }
    }

    /// <summary>
    /// Tests that the classic data gets the rates which the server runs with: experience, money and the drop chances.
    /// </summary>
    [Test]
    public void RatesAreConfigured()
    {
        Assert.That(this._gameConfiguration.ExperienceRate, Is.EqualTo(ClassicRates.ExperienceRate));
        Assert.That(this._gameConfiguration.ItemDropDuration, Is.EqualTo(TimeSpan.FromSeconds(50)));
        Assert.That(this._gameConfiguration.GlobalBaseAttributeValues.Single(a => a.Definition?.Id == Stats.MoneyAmountRate.Id).Value, Is.EqualTo(100));

        double ChanceOf(Guid id) => this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == id).Chance;
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(4)), Is.EqualTo(0.02), "jewels");
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(3)), Is.EqualTo(0.01), "excellent items");
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(10, 1)), Is.EqualTo(0.05), "Loch's Feather");
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(0, 23, 4)), Is.EqualTo(0.5), "Scroll of Emperor (Dark Knight)");
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(1, 26, 0)), Is.EqualTo(0.5), "Soul Shard of Wizard");
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(3, 24, 6)), Is.EqualTo(0.5), "Broken Sword (Blade Knight)");
        Assert.That(ChanceOf(GuidHelper.CreateGuid<DropItemGroup>(14, 11, 7)), Is.EqualTo(0.02), "Box of Heaven");

        var jewels = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == GuidHelper.CreateGuid<DropItemGroup>(4));
        Assert.That(jewels.PossibleItems.Any(i => ClassicRates.ItemsNotInJewelDrop.Contains((i.Group, i.Number))), Is.False, "no Town Portal Scroll and Jewel of Creation");
        Assert.That(jewels.PossibleItems.Any(i => i is { Group: 14, Number: 13 }), Is.True, "Jewel of Bless");
    }

    /// <summary>
    /// Tests the settings of the classic server which aren't rates: the VIP server, the Box of Kundun content,
    /// the bows without ammunition, the ticket parts without drops and the Arena spawn gate.
    /// </summary>
    [Test]
    public async Task ServerSettingsAreConfiguredAsync()
    {
        var servers = (await this._context.GetAsync<GameServerDefinition>().ConfigureAwait(false)).OrderBy(s => s.ServerID).ToList();
        Assert.That(servers.Select(s => (int)s.ServerID), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(servers[0].ExperienceRate, Is.EqualTo(1.0f));
        Assert.That(servers[0].JoinRequirements, Is.Empty);
        Assert.That(servers[1].ExperienceRate, Is.EqualTo(1.0f), "the VIP accounts have their bonus on every server, so the VIP server must not add another one");
        Assert.That(servers[1].JoinRequirements.Select(r => (r.Attribute?.Id, r.MinimumValue)), Is.EqualTo(new[] { ((Guid?)Stats.IsVip.Id, 1) }));

        var boxOfLuck = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        for (var level = ClassicBoxes.FirstBoxOfKundunLevel; level <= ClassicBoxes.LastBoxOfKundunLevel; level++)
        {
            Assert.That(ClassicBoxes.GetBoxOfKundunItemGroup(boxOfLuck, level)?.Chance, Is.EqualTo(1.0), $"Box of Luck +{level}");
            Assert.That(boxOfLuck.DropItems.Count(g => g.SourceItemLevel == level), Is.EqualTo(1), $"Box of Luck +{level} has no zen");
        }

        var bowPowerUps = this._gameConfiguration.Items.Where(i => i.Group == 4).SelectMany(i => i.BasePowerUpAttributes).Where(p => p.TargetAttribute == Stats.AmmunitionConsumptionRate).ToList();
        Assert.That(bowPowerUps, Is.Not.Empty);
        Assert.That(bowPowerUps.Select(p => p.BaseValue), Is.All.EqualTo(0));

        var ticketPartDrops = this._gameConfiguration.DropItemGroups.Where(g => g.PossibleItems.Any(i => ClassicEvents.TicketPartsWithoutDrop.Contains((i.Group, i.Number))));
        Assert.That(ticketPartDrops, Is.Empty);
        Assert.That(this._gameConfiguration.Maps.SelectMany(m => m.DropItemGroups).Where(g => g.PossibleItems.Any(i => i is { Group: 13, Number: 16 })), Is.Not.Empty, "the Scroll of Archangel still drops");


        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6 && m.Discriminator == 0);
        var spawnGates = arena.ExitGates.Where(g => g.IsSpawnGate).Select(g => (g.X1, g.Y1, g.X2, g.Y2)).ToList();
        Assert.That(spawnGates, Is.EqualTo(new[] { ((byte)62, (byte)121, (byte)62, (byte)121) }));
        var warp = this._gameConfiguration.WarpList.Single(w => w.Gate?.Map == arena).Gate!;
        Assert.That((warp.X1, warp.Y1, warp.X2, warp.Y2), Is.EqualTo(ClassicArenaSpawnGate.Area));
        var walkMap = new GameMapTerrain(arena).WalkMap;
        Assert.That(walkMap[62, 121] && walkMap[62, 120], Is.True);
        Assert.That(spawnGates, Does.Not.Contain(ClassicArenaSpawnGate.OriginalArea));
    }

    /// <summary>
    /// Lists the active content with an unknown version, which is not restricted. Informational only.
    /// </summary>
    [Test]
    [Explicit]
    public void ListActiveContentWithUnknownVersion()
    {
        foreach (var map in this._gameConfiguration.Maps.Where(m => m.IsActive && m.IntroducedIn == GameVersion.Unknown))
        {
            TestContext.Out.WriteLine($"Map {map.Number}: {map.Name}");
        }

        foreach (var item in this._gameConfiguration.Items.Where(m => m.IsActive && m.IntroducedIn == GameVersion.Unknown).OrderBy(i => i.Group).ThenBy(i => i.Number))
        {
            TestContext.Out.WriteLine($"Item {item.Group}/{item.Number}: {item.Name}");
        }

        foreach (var monster in this._gameConfiguration.Monsters.Where(m => m.IsActive && m.IntroducedIn == GameVersion.Unknown).OrderBy(m => m.Number))
        {
            TestContext.Out.WriteLine($"Monster {monster.Number}: {monster.Designation}");
        }

        foreach (var miniGame in this._gameConfiguration.MiniGameDefinitions.Where(m => m.IsActive && m.IntroducedIn == GameVersion.Unknown))
        {
            TestContext.Out.WriteLine($"MiniGame {miniGame.Type} {miniGame.GameLevel}");
        }
    }

    /// <summary>
    /// Tests that the Box of Heaven (Box of Luck +7) always drops a normal +7 to +11 weapon or armor piece,
    /// up to the tier of Dragon Armor, and never zen.
    /// </summary>
    [Test]
    public void BoxOfHeavenDropsNormalEquipment()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var group = box.DropItems.Single(g => g.SourceItemLevel == ClassicBoxes.BoxOfHeavenLevel);

        Assert.That(group.ItemType, Is.EqualTo(SpecialItemType.RandomItem));
        Assert.That(group.Chance, Is.EqualTo(1.0));
        Assert.That(group.MinimumLevel, Is.EqualTo(7));
        Assert.That(group.MaximumLevel, Is.EqualTo(11));
        Assert.That(group.PossibleItems, Is.EquivalentTo(this._gameConfiguration.Items.Where(ClassicBoxes.IsBoxOfHeavenItem)));
        Assert.That(group.PossibleItems, Has.All.Matches<ItemDefinition>(i => i.Group <= 11 && i.IsActive && !i.IsAmmunition && i.DropLevel <= 59));
        Assert.That(group.PossibleItems.Select(i => (i.Group, i.Number)), Does.Contain(((byte)0, (short)0)).And.Contain(((byte)8, (short)0)).And.Contain(((byte)6, (short)0)));
    }

    /// <summary>
    /// Verifies that version 4 removes high-grade rewards without restoring manually excluded items.
    /// </summary>
    [Test]
    public async Task UpdateCapsBoxOfHeavenRewardsAsync()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var group = box.DropItems.Single(g => g.SourceItemLevel == ClassicBoxes.BoxOfHeavenLevel);
        var low = group.PossibleItems.First(i => i.DropLevel < 59);
        group.PossibleItems.Remove(low);
        group.PossibleItems.Add(this._gameConfiguration.Items.Single(i => i.Group == 8 && i.Number == 16));
        var update = new ClassicBoxesUpdatePlugIn();
        await this.SetBoxUpdateVersionAsync(update, 3).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(group.PossibleItems.Any(i => i.DropLevel > 59), Is.False);
        Assert.That(group.PossibleItems, Does.Not.Contain(low));
        Assert.That(group.PossibleItems.Any(i => i.Group == 8 && i.Number == 1), Is.True);
        group.PossibleItems.Add(low);
    }

    /// <summary>
    /// Tests that monsters of level 30 and above drop the Box of Heaven on all maps with the common jewel drop.
    /// </summary>
    [Test]
    public void MonstersDropBoxOfHeaven()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicBoxes.GetBoxOfHeavenMonsterDropId());

        Assert.That(dropGroup.PossibleItems, Is.EquivalentTo(new[] { box }));
        Assert.That(dropGroup.ItemLevel, Is.EqualTo(ClassicBoxes.BoxOfHeavenLevel));
        Assert.That(dropGroup.Chance, Is.EqualTo(ClassicBoxes.BoxOfHeavenDropChance));
        Assert.That(dropGroup.MinimumMonsterLevel, Is.EqualTo(30));

        var mapsWithJewels = this._gameConfiguration.Maps.Where(m => m.DropItemGroups.Any(g => g.ItemType == SpecialItemType.Jewel)).ToList();
        Assert.That(mapsWithJewels.Select(m => (int)m.Number), Does.Contain(0).And.Contain(2).And.Contain(7));
        Assert.That(mapsWithJewels, Has.All.Matches<GameMapDefinition>(m => m.DropItemGroups.Contains(dropGroup)));
    }

    /// <summary>
    /// Tests that the rings and pendants don't drop randomly like other equipment, but with their own rarer drop groups
    /// on all maps with the common jewel drop, and that the Box of Kundun +2 and +3 still drop them as excellent items.
    /// </summary>
    [Test]
    public void RingsAndPendantsDropRarely()
    {
        this.AssertJewelryDrops();

        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var jewelry = this._gameConfiguration.Items.Where(i => ClassicJewelryDrops.Jewelry.Contains((i.Group, i.Number))).ToList();
        var fromBoxes = ClassicBoxes.GetBoxOfKundunItemGroup(box, 9)!.PossibleItems
            .Concat(ClassicBoxes.GetBoxOfKundunItemGroup(box, 10)!.PossibleItems);
        Assert.That(fromBoxes.Intersect(jewelry), Is.EquivalentTo(jewelry));
    }

    /// <summary>
    /// Tests that the update makes the rings and pendants rarer on an existing classic database, where they still drop
    /// randomly and the jewelry drop groups are missing, and that applying it again doesn't add anything twice.
    /// </summary>
    [Test]
    public async Task UpdateMakesRingsAndPendantsRarerAsync()
    {
        var jewelry = this._gameConfiguration.Items.Where(i => ClassicJewelryDrops.Jewelry.Contains((i.Group, i.Number))).ToList();
        foreach (var item in jewelry)
        {
            item.DropsFromMonsters = true;
        }

        foreach (var id in new[] { ClassicJewelryDrops.GetNormalDropGroupId(), ClassicJewelryDrops.GetExcellentDropGroupId() })
        {
            var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == id);
            this._gameConfiguration.DropItemGroups.Remove(dropGroup);
            foreach (var map in this._gameConfiguration.Maps)
            {
                map.DropItemGroups.Remove(dropGroup);
            }
        }

        var update = new ClassicJewelryDropsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertJewelryDrops();
        var lorencia = this._gameConfiguration.Maps.First(m => m.Number == 0);
        Assert.That(lorencia.DropItemGroups.Count(g => g.GetId() == ClassicJewelryDrops.GetNormalDropGroupId()), Is.EqualTo(1));
        Assert.That(lorencia.DropItemGroups.Count(g => g.GetId() == ClassicJewelryDrops.GetExcellentDropGroupId()), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that the Jewel of Chaos has no maximum monster level, like the other jewels of the common jewel drop.
    /// </summary>
    [Test]
    public void JewelOfChaosDropsFromHighMonsters()
    {
        this.AssertJewelOfChaosDrop();
    }

    /// <summary>
    /// Tests that the update removes the maximum monster level of the Jewel of Chaos on an existing classic database,
    /// and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateLetsHighMonstersDropJewelOfChaosAsync()
    {
        this._gameConfiguration.Items.Single(i => i.Group == 12 && i.Number == 15).MaximumDropLevel = 66;

        var update = new ClassicJewelOfChaosDropUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertJewelOfChaosDrop();

        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        this.AssertJewelOfChaosDrop();
    }

    /// <summary>
    /// Tests that Caren the Barmaid sells the Box of Kundun +1 to +4, without overlapping other items.
    /// </summary>
    [Test]
    public void CarenSellsBoxesOfKundun()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var store = this._gameConfiguration.Monsters.Single(m => m.Number == 244).MerchantStore!;

        Assert.That(store.Items.Where(i => i.Definition == box).Select(i => (int)i.Level), Is.EquivalentTo(new[] { 8, 9, 10, 11 }));

        static IEnumerable<int> Cells(Item item) => Enumerable.Range(0, item.Definition!.Height)
            .SelectMany(r => Enumerable.Range(0, item.Definition.Width).Select(c => item.ItemSlot + (r * 8) + c));
        Assert.That(store.Items.SelectMany(Cells), Is.Unique);
    }

    /// <summary>
    /// Tests that the update changes the Box of Heaven and the store of Caren the Barmaid of an existing classic database,
    /// which still has the jewel and zen drops of the Box of Heaven, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateChangesBoxOfHeavenAndCarensStoreAsync()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var group = box.DropItems.Single(g => g.SourceItemLevel == ClassicBoxes.BoxOfHeavenLevel);
        group.PossibleItems.Clear();
        group.PossibleItems.Add(this._gameConfiguration.Items.Single(i => i.Group == 14 && i.Number == 13));
        group.Chance = 0.5;
        group.MinimumLevel = 0;
        group.MaximumLevel = 0;
        var zen = this._context.CreateNew<ItemDropItemGroup>();
        zen.ItemType = SpecialItemType.Money;
        zen.MoneyAmount = 1000;
        zen.SourceItemLevel = ClassicBoxes.BoxOfHeavenLevel;
        zen.Chance = 1.0;
        box.DropItems.Add(zen);

        var store = this._gameConfiguration.Monsters.Single(m => m.Number == 244).MerchantStore!;
        foreach (var boxItem in store.Items.Where(i => i.Definition == box).ToList())
        {
            store.Items.Remove(boxItem);
        }

        var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicBoxes.GetBoxOfHeavenMonsterDropId());
        this._gameConfiguration.DropItemGroups.Remove(dropGroup);
        foreach (var map in this._gameConfiguration.Maps)
        {
            map.DropItemGroups.Remove(dropGroup);
        }

        var update = new ClassicBoxesUpdatePlugIn();
        await this.SetBoxUpdateVersionAsync(update, 0).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(box.DropItems.Where(g => g.SourceItemLevel == ClassicBoxes.BoxOfHeavenLevel), Is.EquivalentTo(new[] { group }));
        Assert.That(group.Chance, Is.EqualTo(1.0));
        Assert.That(group.MinimumLevel, Is.EqualTo(7));
        Assert.That(group.MaximumLevel, Is.EqualTo(11));
        Assert.That(group.PossibleItems, Is.EquivalentTo(this._gameConfiguration.Items.Where(ClassicBoxes.IsBoxOfHeavenItem)));
        Assert.That(store.Items.Where(i => i.Definition == box).Select(i => (int)i.Level), Is.EquivalentTo(new[] { 8, 9, 10, 11 }));

        var newDropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicBoxes.GetBoxOfHeavenMonsterDropId());
        var lorencia = this._gameConfiguration.Maps.First(m => m.Number == 0);
        Assert.That(lorencia.DropItemGroups.Count(g => g == newDropGroup), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that only the Dark Phoenix and Hell Maine drop the Box of Kundun +5, and that only Thompson the Merchant sells it.
    /// </summary>
    [Test]
    public void BoxOfKundunPlus5IsDroppedByStrongestBossesOnly()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;

        Assert.That(this._gameConfiguration.DropItemGroups.Where(g => g.ItemLevel == ClassicBoxes.LastBoxOfKundunLevel && g.PossibleItems.Contains(box)).Select(g => (int)g.Monster!.Number), Is.EquivalentTo(new[] { 77, 309 }));
        Assert.That(this._gameConfiguration.Monsters.Where(m => m.MerchantStore is not null).Where(m => m.MerchantStore!.Items.Any(i => i.Definition == box && i.Level == ClassicBoxes.LastBoxOfKundunLevel)).Select(m => (int)m.Number), Is.EqualTo(new[] { (int)MedalMerchantConfiguration.DefaultMerchantNumber }));
        Assert.That(this._gameConfiguration.Monsters.Single(m => m.Number == 82).DropItemGroups.Select(g => (int)g.ItemLevel!.Value), Is.EqualTo(new[] { (int)ClassicBoxes.HighestBoxOfKundunLevel }), "Golden Tantalos");
    }

    /// <summary>
    /// Tests that the update holds the Box of Kundun +5 back in an existing classic database, in which Caren the Barmaid
    /// sells it and the Golden Tantalos drops it, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateHoldsBoxOfKundunPlus5BackAsync()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var store = this._gameConfiguration.Monsters.Single(m => m.Number == 244).MerchantStore!;
        var plus5 = this._context.CreateNew<Item>();
        plus5.Definition = box;
        plus5.Level = ClassicBoxes.LastBoxOfKundunLevel;
        plus5.Durability = 1;
        plus5.ItemSlot = 119;
        store.Items.Add(plus5);
        var tantalosDrop = this._gameConfiguration.Monsters.Single(m => m.Number == 82).DropItemGroups.Single();
        tantalosDrop.ItemLevel = ClassicBoxes.LastBoxOfKundunLevel;
        var dropGroupCount = this._gameConfiguration.DropItemGroups.Count;

        var update = new ClassicBoxesUpdatePlugIn();
        await this.SetBoxUpdateVersionAsync(update, 2).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(store.Items.Where(i => i.Definition == box).Select(i => (int)i.Level), Is.EquivalentTo(new[] { 8, 9, 10, 11 }));
        Assert.That(tantalosDrop.ItemLevel, Is.EqualTo(ClassicBoxes.HighestBoxOfKundunLevel));
        Assert.That(this._gameConfiguration.DropItemGroups, Has.Count.EqualTo(dropGroupCount));
        var phoenixBox = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicBosses.GetDropGroupId(ClassicBosses.Bosses.Single(b => b.MonsterNumber == 77), 0));
        Assert.That(phoenixBox.ItemLevel, Is.EqualTo(ClassicBoxes.LastBoxOfKundunLevel), "the Dark Phoenix keeps its Box of Kundun +5");
    }

    /// <summary>
    /// Tests that no Box of Kundun gives the excellent Archangel weapons, and that the +5 still has active weapons and armor.
    /// </summary>
    [Test]
    public void BoxesOfKundunHaveNoArchangelWeapons()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var weapons = this.GetArchangelWeapons();

        Assert.That(weapons, Has.Count.EqualTo(ClassicBoxes.ArchangelWeapons.Count));
        for (var level = ClassicBoxes.FirstBoxOfKundunLevel; level <= ClassicBoxes.LastBoxOfKundunLevel; level++)
        {
            Assert.That(ClassicBoxes.GetBoxOfKundunItemGroup(box, level)!.PossibleItems.Intersect(weapons), Is.Empty, $"Box of Luck +{level}");
        }

        var plus4 = ClassicBoxes.GetBoxOfKundunItemGroup(box, ClassicBoxes.BoxOfKundunPlus4Level)!;
        Assert.That(plus4.PossibleItems.Select(i => (i.Group, i.Number)), Does.Contain(((byte)0, (short)16)), "Sword of Destruction stays in the +4");
        var activePlus5 = ClassicBoxes.GetBoxOfKundunItemGroup(box, ClassicBoxes.LastBoxOfKundunLevel)!.PossibleItems.Where(i => i.IsActive).ToList();
        Assert.That(activePlus5, Is.Not.Empty);
    }

    /// <summary>
    /// Tests that the update removes the Archangel weapons from the boxes of an existing classic database, in which they are
    /// in the Box of Kundun +4 (version 1) or +5 (versions 2 to 4), and that applying it again changes nothing.
    /// </summary>
    /// <param name="installedVersion">The installed version of the update.</param>
    /// <param name="boxLevel">The level of the Box of Luck which has the weapons.</param>
    [TestCase(1, ClassicBoxes.BoxOfKundunPlus4Level)]
    [TestCase(2, ClassicBoxes.LastBoxOfKundunLevel)]
    [TestCase(3, ClassicBoxes.LastBoxOfKundunLevel)]
    [TestCase(4, ClassicBoxes.LastBoxOfKundunLevel)]
    public async Task UpdateRemovesArchangelWeaponsFromBoxesOfKundunAsync(int installedVersion, byte boxLevel)
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var itemGroup = ClassicBoxes.GetBoxOfKundunItemGroup(box, boxLevel)!;
        var expectedItems = itemGroup.PossibleItems.ToList();
        foreach (var weapon in this.GetArchangelWeapons())
        {
            itemGroup.PossibleItems.Add(weapon);
        }

        var update = new ClassicBoxesUpdatePlugIn();
        await this.SetBoxUpdateVersionAsync(update, installedVersion).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(itemGroup.PossibleItems, Is.EquivalentTo(expectedItems));
    }

    /// <summary>
    /// Tests that the update of an existing classic database, whose Boxes of Kundun give zen in 10 % of the cases,
    /// lets them always give an excellent item and keeps their items and the zen of the other boxes.
    /// </summary>
    [Test]
    public async Task UpdateLetsBoxesOfKundunAlwaysGiveItemsAsync()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var otherGroups = box.DropItems.Where(g => g.SourceItemLevel is < ClassicBoxes.FirstBoxOfKundunLevel or > ClassicBoxes.LastBoxOfKundunLevel).ToList();
        var itemCounts = new List<int>();
        for (var level = ClassicBoxes.FirstBoxOfKundunLevel; level <= ClassicBoxes.LastBoxOfKundunLevel; level++)
        {
            var itemGroup = ClassicBoxes.GetBoxOfKundunItemGroup(box, level)!;
            itemGroup.Chance = 0.9;
            itemCounts.Add(itemGroup.PossibleItems.Count);
            var money = this._context.CreateNew<ItemDropItemGroup>();
            money.SourceItemLevel = level;
            money.ItemType = SpecialItemType.Money;
            money.Chance = 1.0;
            money.MoneyAmount = 50000;
            box.DropItems.Add(money);
        }

        var update = new ClassicBoxesUpdatePlugIn();
        await this.SetBoxUpdateVersionAsync(update, 5).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var generator = new DefaultDropGenerator(this._gameConfiguration, Rand.GetRandomizer());
        for (var level = ClassicBoxes.FirstBoxOfKundunLevel; level <= ClassicBoxes.LastBoxOfKundunLevel; level++)
        {
            var group = box.DropItems.Single(g => g.SourceItemLevel == level);
            Assert.That(group.Chance, Is.EqualTo(1.0));
            Assert.That(group.PossibleItems, Has.Count.EqualTo(itemCounts[level - ClassicBoxes.FirstBoxOfKundunLevel]));
            for (var i = 0; i < 2000; i++)
            {
                var (item, droppedMoney, _) = generator.GenerateItemDrop(box.DropItems.Where(g => g.SourceItemLevel == level));
                Assert.That(droppedMoney, Is.Null, $"Box of Luck +{level}");
                Assert.That(item, Is.Not.Null, $"Box of Luck +{level}");
                Assert.That(item!.ItemOptions.Any(o => o.ItemOption?.OptionType == ItemOptionTypes.Excellent), Is.True, $"{item.Definition!.Name} of Box of Luck +{level}");
            }
        }

        Assert.That(box.DropItems.Where(g => g.SourceItemLevel is < ClassicBoxes.FirstBoxOfKundunLevel or > ClassicBoxes.LastBoxOfKundunLevel), Is.EquivalentTo(otherGroups));
    }

    /// <summary>
    /// Tests that the boss list update removes the configuration of the former "/bosses" chat command plugin,
    /// and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateRemovesFormerBossStatusChatCommandAsync()
    {
        var removed = this._context.CreateNew<PlugInConfiguration>();
        removed.TypeId = ClassicBossListsUpdatePlugIn.RemovedBossStatusChatCommandPlugInId;
        removed.IsActive = true;
        this._gameConfiguration.PlugInConfigurations.Add(removed);
        var count = this._gameConfiguration.PlugInConfigurations.Count;

        var update = new ClassicBossListsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.PlugInConfigurations, Does.Not.Contain(removed));
        Assert.That(this._gameConfiguration.PlugInConfigurations, Has.Count.EqualTo(count - 1));
    }

    /// <summary>
    /// Tests that the classic data doesn't run the Raklion event, because its maps are removed.
    /// </summary>
    [Test]
    public void RaklionIsInactive()
    {
        var raklion = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Raklion.RaklionPlugIn).GUID);
        Assert.That(raklion.IsActive, Is.False);
    }

    /// <summary>
    /// Tests that the update of the leftovers of removed content deactivates the Raklion event and removes the configurations
    /// of the removed classic updates, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateRemovesLeftoversOfRemovedContentAsync()
    {
        var raklion = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Raklion.RaklionPlugIn).GUID);
        raklion.IsActive = true;
        foreach (var typeId in ClassicRemovedContentLeftoversUpdatePlugIn.RemovedUpdatePlugInIds)
        {
            var removed = this._context.CreateNew<PlugInConfiguration>();
            removed.TypeId = typeId;
            removed.IsActive = true;
            this._gameConfiguration.PlugInConfigurations.Add(removed);
        }

        var count = this._gameConfiguration.PlugInConfigurations.Count;

        var update = new ClassicRemovedContentLeftoversUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(raklion.IsActive, Is.False);
        Assert.That(this._gameConfiguration.PlugInConfigurations.Any(c => ClassicRemovedContentLeftoversUpdatePlugIn.RemovedUpdatePlugInIds.Contains(c.TypeId)), Is.False);
        Assert.That(this._gameConfiguration.PlugInConfigurations, Has.Count.EqualTo(count - ClassicRemovedContentLeftoversUpdatePlugIn.RemovedUpdatePlugInIds.Count));
    }

    /// <summary>
    /// Tests that the classic data doesn't run the Crywolf event, because the players can't reach the fortress.
    /// </summary>
    [Test]
    public void CrywolfIsInactive()
    {
        var crywolf = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Crywolf.CrywolfPlugIn).GUID);
        Assert.That(crywolf.IsActive, Is.False);
    }

    /// <summary>
    /// Tests that the update deactivates the Crywolf event of an existing classic database, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateDeactivatesCrywolfAsync()
    {
        var crywolf = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Crywolf.CrywolfPlugIn).GUID);
        crywolf.IsActive = true;
        var count = this._gameConfiguration.PlugInConfigurations.Count;

        var update = new ClassicCrywolfEventUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(crywolf.IsActive, Is.False);
        Assert.That(this._gameConfiguration.PlugInConfigurations, Has.Count.EqualTo(count));
    }

    /// <summary>
    /// Tests that the Chaos Goblin creates only the first and second wings of Dark Wizard, Dark Knight, Fairy Elf and Magic Gladiator,
    /// and no wings of the Summoner, capes or third wings.
    /// </summary>
    [Test]
    public void ChaosGoblinCreatesOnlyClassicWings()
    {
        this.AssertClassicWingCraftings();
    }

    /// <summary>
    /// Tests that the update removes the Summoner wings from the wing combinations of an existing classic database,
    /// and deletes the combinations of the capes and third wings, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateRestrictsWingCraftingsAsync()
    {
        var chaosGoblin = this._gameConfiguration.Monsters.Single(m => m.NpcWindow == NpcWindow.ChaosMachine);
        ItemDefinition GetItem(byte group, short number) => this._gameConfiguration.Items.Single(i => i.Group == group && i.Number == number);
        void AddResult(SimpleCraftingSettings settings, ItemDefinition item)
        {
            var result = this._context.CreateNew<ItemCraftingResultItem>();
            result.ItemDefinition = item;
            settings.ResultItems.Add(result);
        }

        AddResult(chaosGoblin.ItemCraftings.Single(c => c.Number == 11).SimpleCraftingSettings!, GetItem(12, 41));
        AddResult(chaosGoblin.ItemCraftings.Single(c => c.Number == 7).SimpleCraftingSettings!, GetItem(12, 42));
        foreach (var number in ClassicWingCraftings.RemovedCraftingNumbers)
        {
            var crafting = this._context.CreateNew<ItemCrafting>();
            crafting.Number = number;
            crafting.SimpleCraftingSettings = this._context.CreateNew<SimpleCraftingSettings>();
            AddResult(crafting.SimpleCraftingSettings, GetItem(13, 30));
            chaosGoblin.ItemCraftings.Add(crafting);
        }

        var craftingCount = chaosGoblin.ItemCraftings.Count;

        var update = new ClassicWingCraftingsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertClassicWingCraftings();
        Assert.That(chaosGoblin.ItemCraftings, Has.Count.EqualTo(craftingCount - ClassicWingCraftings.RemovedCraftingNumbers.Count));
    }

    /// <summary>
    /// Tests that the bosses respawn after their delays and drop a Box of Kundun and silver medals on their map only.
    /// </summary>
    [Test]
    public void BossesDropBoxesOfKundunAndSilverMedals()
    {
        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var expected = new (short Monster, short Map, int BoxLevel, int Medals, int Minutes)[]
        {
            (49, 7, 10, 2, 70), // Hydra, Atlans, Box of Kundun +3
            (38, 4, 10, 2, 70), // Balrog, Lost Tower, Box of Kundun +3
            (59, 8, 11, 2, 120), // Zaikan, Tarkan, Box of Kundun +4
            (63, 8, 11, 2, 120), // Death Beam Knight, Tarkan, Box of Kundun +4
            (77, 10, 12, 6, 240), // Dark Phoenix, Icarus, Box of Kundun +5
            (309, 6, 12, 6, 240), // Hell Maine, Arena, Box of Kundun +5
            (309, 33, 12, 6, 240), // Hell Maine, Aida, Box of Kundun +5
        };

        foreach (var (monsterNumber, mapNumber, boxLevel, medals, minutes) in expected)
        {
            var monster = this._gameConfiguration.Monsters.Single(m => m.Number == monsterNumber);
            var map = this._gameConfiguration.Maps.Single(m => m.Number == mapNumber);
            var groups = map.DropItemGroups.Where(g => g.Monster == monster).ToList();

            Assert.That(monster.RespawnDelay, Is.EqualTo(TimeSpan.FromMinutes(minutes)), monster.Designation.ToString());
            Assert.That(groups.All(g => g.Chance >= 1.0 && g.PossibleItems.SequenceEqual(new[] { box })), Is.True);
            Assert.That(groups.Select(g => (int)g.ItemLevel!.Value), Is.EquivalentTo(new[] { boxLevel }.Concat(Enumerable.Repeat(5, medals))));
            Assert.That(monster.NumberOfMaximumItemDrops, Is.GreaterThanOrEqualTo(groups.Count + ClassicBosses.NormalDrops));
            var bossMaps = expected.Where(e => e.Monster == monsterNumber).Select(e => e.Map).ToList();
            Assert.That(this._gameConfiguration.Maps.Where(m => !bossMaps.Contains(m.Number)).SelectMany(m => m.DropItemGroups).Where(g => g.Monster == monster), Is.Empty);
        }
    }

    /// <summary>
    /// Tests that Hell Maine is active and spawns once on a walkable tile outside of the safezone of the Arena.
    /// </summary>
    [Test]
    public void HellMaineSpawnsInArena()
    {
        var hellMaine = this._gameConfiguration.Monsters.Single(m => m.Number == 309);
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6);
        var spawn = arena.MonsterSpawns.Single(s => s.MonsterDefinition == hellMaine);
        var terrain = new GameMapTerrain(arena);

        Assert.That(hellMaine.IsActive, Is.True);
        Assert.That(spawn.Quantity, Is.EqualTo(1));
        Assert.That(spawn.SpawnTrigger, Is.EqualTo(SpawnTrigger.Automatic));
        Assert.That(terrain.WalkMap[spawn.X1, spawn.Y1], Is.True);
        Assert.That(terrain.SafezoneMap[spawn.X1, spawn.Y1], Is.False);
    }

    /// <summary>
    /// Tests that the update adds Hell Maine and its spawn in the Arena to an existing database, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task HellMaineUpdateIsRepeatableAsync()
    {
        var hellMaine = this._gameConfiguration.Monsters.Single(m => m.Number == 309);
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6);
        foreach (var spawn in arena.MonsterSpawns.Where(s => s.MonsterDefinition == hellMaine).ToList())
        {
            arena.MonsterSpawns.Remove(spawn);
        }

        hellMaine.IsActive = false;

        var update = new ClassicBossesUpdatePlugIn();
        await this.SetInstalledBossesVersionAsync(update, 1).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(hellMaine.IsActive, Is.True);
        Assert.That(arena.MonsterSpawns.Count(s => s.MonsterDefinition == hellMaine), Is.EqualTo(1));
        Assert.That(arena.DropItemGroups.Count(g => g.Monster == hellMaine), Is.EqualTo(7));
    }

    /// <summary>
    /// Tests that the update adds the boss drops to an existing database, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task BossesUpdateIsRepeatableAsync()
    {
        var phoenix = this._gameConfiguration.Monsters.Single(m => m.Number == 77);
        var icarus = this._gameConfiguration.Maps.Single(m => m.Number == 10);
        foreach (var group in icarus.DropItemGroups.Where(g => g.Monster == phoenix).ToList())
        {
            icarus.DropItemGroups.Remove(group);
            this._gameConfiguration.DropItemGroups.Remove(group);
        }

        phoenix.RespawnDelay = TimeSpan.FromSeconds(10);

        var update = new ClassicBossesUpdatePlugIn();
        await this.SetInstalledBossesVersionAsync(update, 1).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(phoenix.RespawnDelay, Is.EqualTo(TimeSpan.FromMinutes(240)));
        Assert.That(icarus.DropItemGroups.Count(g => g.Monster == phoenix), Is.EqualTo(7));
        var boss = ClassicBosses.Bosses.Single(b => b.MonsterNumber == 77);
        var ids = Enumerable.Range(0, 7).Select(i => ClassicBosses.GetDropGroupId(boss, (byte)i)).ToList();
        Assert.That(this._gameConfiguration.DropItemGroups.Count(g => ids.Contains(g.GetId())), Is.EqualTo(7));
    }

    /// <summary>
    /// Tests that the update adds the second silver medal of the Hydra and the Balrog to a database with the previous version,
    /// and keeps the respawn delay and the health which were customized in the admin panel.
    /// </summary>
    /// <param name="monsterNumber">The number of the boss.</param>
    /// <param name="mapNumber">The number of the map of the boss.</param>
    [TestCase(49, 7)]
    [TestCase(38, 4)]
    public async Task BossesUpdateAddsSecondSilverMedalAsync(short monsterNumber, short mapNumber)
    {
        var boss = ClassicBosses.Bosses.Single(b => b.MonsterNumber == monsterNumber);
        var monster = this._gameConfiguration.Monsters.Single(m => m.Number == monsterNumber);
        var map = this._gameConfiguration.Maps.Single(m => m.Number == mapNumber);
        var health = monster.Attributes.Single(a => a.AttributeDefinition == Stats.MaximumHealth.GetPersistent(this._gameConfiguration));
        var secondMedal = map.DropItemGroups.Single(g => g.GetId() == ClassicBosses.GetDropGroupId(boss, 2));
        map.DropItemGroups.Remove(secondMedal);
        this._gameConfiguration.DropItemGroups.Remove(secondMedal);
        monster.NumberOfMaximumItemDrops = 2 + ClassicBosses.NormalDrops;
        monster.RespawnDelay = TimeSpan.FromMinutes(45);
        health.Value = 700_000;

        var update = new ClassicBossesUpdatePlugIn();
        var entry = await this.SetInstalledBossesVersionAsync(update, 4).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(map.DropItemGroups.Count(g => g.Monster == monster && g.ItemLevel == MedalItems.SilverMedalLevel), Is.EqualTo(2));
        Assert.That(monster.NumberOfMaximumItemDrops, Is.EqualTo(3 + ClassicBosses.NormalDrops));
        Assert.That(monster.RespawnDelay, Is.EqualTo(TimeSpan.FromMinutes(45)));
        Assert.That(health.Value, Is.EqualTo(700_000));
        Assert.That(entry.Version, Is.EqualTo(update.Version));
    }

    /// <summary>
    /// Tests that the bosses are much stronger than normal monsters, and that the strength update sets
    /// the values again, also when it's applied twice, without duplicating the attributes.
    /// </summary>
    [Test]
    public async Task BossesAreStrongAsync()
    {
        foreach (var boss in ClassicBosses.Bosses)
        {
            var monster = this._gameConfiguration.Monsters.Single(m => m.Number == boss.MonsterNumber);
            Assert.That(GetValue(monster, Stats.MaximumHealth), Is.EqualTo(boss.Strength.Health), boss.Name);
            Assert.That(GetValue(monster, Stats.DefenseBase), Is.EqualTo(boss.Strength.Defense), boss.Name);
            Assert.That(boss.Strength.Health, Is.GreaterThanOrEqualTo(500_000), boss.Name);
        }

        var phoenix = this._gameConfiguration.Monsters.Single(m => m.Number == 77);
        phoenix.Attributes.Single(a => a.AttributeDefinition == Stats.MaximumHealth.GetPersistent(this._gameConfiguration)).Value = 95_000;
        phoenix.Attributes.Single(a => a.AttributeDefinition == Stats.MaximumPhysBaseDmg.GetPersistent(this._gameConfiguration)).Value = 3_500;
        var attributeCount = phoenix.Attributes.Count;

        var update = new ClassicBossStrengthUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(GetValue(phoenix, Stats.MaximumHealth), Is.EqualTo(5_000_000));
        Assert.That((GetValue(phoenix, Stats.MinimumPhysBaseDmg), GetValue(phoenix, Stats.MaximumPhysBaseDmg)), Is.EqualTo((2_100f, 2_450f)));
        var hellMaine = this._gameConfiguration.Monsters.Single(m => m.Number == 309);
        Assert.That((GetValue(hellMaine, Stats.MinimumPhysBaseDmg), GetValue(hellMaine, Stats.MaximumPhysBaseDmg)), Is.EqualTo((2_352f, 2_744f)));
        Assert.That(phoenix.Attributes.Count, Is.EqualTo(attributeCount));

        float GetValue(MonsterDefinition monster, AttributeSystem.AttributeDefinition attribute)
            => monster.Attributes.Single(a => a.AttributeDefinition == attribute.GetPersistent(this._gameConfiguration)).Value;
    }

    /// <summary>
    /// Tests that Phantom Knight, Drakan, Alpha Crust and Great Drakan have their original stats, and that the update sets
    /// them back on an existing database with the stronger ones, also when it's applied twice, without duplicating the attributes.
    /// </summary>
    [Test]
    public async Task IcarusMonstersHaveOriginalStrengthAsync()
    {
        this.AssertIcarusMonstersHaveOriginalStrength();

        var monsters = ClassicIcarusMonsters.Monsters.Select(m => this._gameConfiguration.Monsters.Single(d => d.Number == m.MonsterNumber)).ToList();
        var attributeCounts = monsters.Select(m => m.Attributes.Count).ToList();
        foreach (var (number, _, strength) in ClassicIcarusMonsters.Monsters)
        {
            var monster = this._gameConfiguration.Monsters.Single(m => m.Number == number);
            var stronger = new ClassicBosses.BossStrength(strength.Health * 2, strength.MinimumDamage * 4, strength.MaximumDamage * 4, strength.Defense * 2, strength.AttackRate * 4, strength.DefenseRate * 4);
            ClassicBosses.ApplyStrength(this._context, this._gameConfiguration, monster, stronger);
        }

        var update = new ClassicIcarusMonsterOriginalStrengthUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertIcarusMonstersHaveOriginalStrength();
        Assert.That(monsters.Select(m => m.Attributes.Count), Is.EqualTo(attributeCounts));
        Assert.That(update.IsMandatory, Is.True);
    }

    /// <summary>
    /// Tests that Thompson the Merchant stands on a walkable safezone tile next to the fountain of Lorencia,
    /// sells only the Box of Kundun +3, +4 and +5 and the active Magic Backpack, and that the medal merchant plugin is active with their prices.
    /// </summary>
    [Test]
    public void MedalMerchantSellsBoxesOfKundun()
    {
        var merchant = this._gameConfiguration.Monsters.Single(m => m.Number == MedalMerchantConfiguration.DefaultMerchantNumber);
        var lorencia = this._gameConfiguration.Maps.Single(m => m.Number == 0);
        var spawn = lorencia.MonsterSpawns.Single(s => s.MonsterDefinition == merchant);
        var terrain = new GameMapTerrain(lorencia);

        Assert.That(merchant.IsActive, Is.True);
        Assert.That(merchant.NpcWindow, Is.EqualTo(NpcWindow.Merchant));
        Assert.That((spawn.X1, spawn.Y1), Is.EqualTo((ClassicMedalMerchant.X, ClassicMedalMerchant.Y)));
        Assert.That(terrain.WalkMap[spawn.X1, spawn.Y1] && terrain.SafezoneMap[spawn.X1, spawn.Y1], Is.True);
        Assert.That(lorencia.MonsterSpawns.Where(s => s != spawn).Any(s => s.X1 == spawn.X1 && s.Y1 == spawn.Y1), Is.False);
        var townSpawns = this._gameConfiguration.Maps.SelectMany(m => m.MonsterSpawns).Where(s => s.MonsterDefinition == merchant && s != spawn).ToList();
        Assert.That(townSpawns.Select(s => (int)s.GameMap!.Number).Order(), Is.EqualTo(new[] { 2, 3 }), "Lorencia, Devias and Noria");
        foreach (var townSpawn in townSpawns)
        {
            var townTerrain = new GameMapTerrain(townSpawn.GameMap!);
            Assert.That(townTerrain.WalkMap[townSpawn.X1, townSpawn.Y1] && townTerrain.SafezoneMap[townSpawn.X1, townSpawn.Y1], Is.True);
            Assert.That(townSpawn.GameMap!.MonsterSpawns.Where(s => s != townSpawn).Any(s => s.X1 == townSpawn.X1 && s.Y1 == townSpawn.Y1), Is.False);
        }

        var box = ClassicBoxes.GetBoxOfLuck(this._gameConfiguration)!;
        var backpack = this._gameConfiguration.Items.Single(i => i.Group == 14 && i.Number == 162);
        Assert.That(backpack.IsActive, Is.True);
        Assert.That(merchant.MerchantStore!.Items.Where(i => i.Definition == box).Select(i => (int)i.Level).Order(), Is.EqualTo(new[] { 10, 11, 12 }));
        Assert.That(merchant.MerchantStore.Items.Where(i => i.Definition != box).Select(i => i.Definition), Is.EqualTo(new[] { backpack }));

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MedalMerchantPlugIn).GUID);
        var configuration = plugIn.GetConfiguration<MedalMerchantConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(plugIn.IsActive, Is.True);
        Assert.That(configuration!.MerchantNumber, Is.EqualTo(merchant.Number));
        Assert.That(merchant.MerchantStore.Items.Select(i => configuration.GetPrice(i)?.SilverMedals).Order(), Is.EqualTo(new int?[] { 5, 10, 15, 30 }));
    }

    /// <summary>
    /// Tests that the medal merchant update replaces the potions of the store by the boxes and adds the spawn
    /// to an existing database, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task MedalMerchantUpdateIsRepeatableAsync()
    {
        var merchant = this._gameConfiguration.Monsters.Single(m => m.Number == MedalMerchantConfiguration.DefaultMerchantNumber);
        var lorencia = this._gameConfiguration.Maps.Single(m => m.Number == 0);
        lorencia.MonsterSpawns.Remove(lorencia.MonsterSpawns.Single(s => s.MonsterDefinition == merchant));
        var potion = this._context.CreateNew<Item>();
        potion.Definition = this._gameConfiguration.Items.First(i => i.Group == 14 && i.Number == 3);
        potion.ItemSlot = 100;
        merchant.MerchantStore!.Items.Add(potion);
        merchant.IsActive = false;
        var backpack = this._gameConfiguration.Items.Single(i => i.Group == 14 && i.Number == 162);
        merchant.MerchantStore.Items.Remove(merchant.MerchantStore.Items.Single(i => i.Definition == backpack));
        backpack.IsActive = false;

        var update = new ClassicMedalMerchantUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(merchant.IsActive, Is.True);
        Assert.That(lorencia.MonsterSpawns.Count(s => s.MonsterDefinition == merchant), Is.EqualTo(1));
        Assert.That(merchant.MerchantStore.Items.Where(i => i.Definition != backpack).Select(i => (int)i.Level).Order(), Is.EqualTo(new[] { 10, 11, 12 }));
        Assert.That(merchant.MerchantStore.Items.Count(i => i.Definition == backpack), Is.EqualTo(1));
        Assert.That(backpack.IsActive, Is.True);
        Assert.That(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MedalMerchantPlugIn).GUID).IsActive, Is.True);
    }

    /// <summary>
    /// Tests that the Jewels of Bless, Soul, Chaos and Creation can be bundled with the numbers which the client sends,
    /// and that Lahap stands on a free, walkable safezone tile next to the fountain of Lorencia.
    /// </summary>
    [Test]
    public void JewelsCanBeBundledAtLahapInLorencia()
    {
        var expectedMixes = new (byte Number, byte Group, short Jewel, short Bundle)[]
        {
            (0, 14, 13, 30), // Jewel of Bless
            (1, 14, 14, 31), // Jewel of Soul
            (3, 14, 22, 137), // Jewel of Creation
            (7, 12, 15, 141), // Jewel of Chaos
        };
        foreach (var (number, group, jewel, bundle) in expectedMixes)
        {
            var mix = this._gameConfiguration.JewelMixes.Single(m => m.Number == number);
            Assert.That(mix.SingleJewel, Is.Not.Null.And.Matches<ItemDefinition>(i => i.Group == group && i.Number == jewel), $"single jewel of mix {number}");
            Assert.That(mix.MixedJewel, Is.Not.Null.And.Matches<ItemDefinition>(i => i.Group == 12 && i.Number == bundle && i.MaximumItemLevel == 2), $"bundle of mix {number}");
        }

        var lahap = this._gameConfiguration.Monsters.Single(m => m.Number == 256);
        var lorencia = this._gameConfiguration.Maps.Single(m => m.Number == 0);
        var spawn = lorencia.MonsterSpawns.Single(s => s.MonsterDefinition == lahap);
        var terrain = new GameMapTerrain(lorencia);

        Assert.That(lahap.IsActive, Is.True);
        Assert.That(lahap.NpcWindow, Is.EqualTo(NpcWindow.Lahap));
        Assert.That((spawn.X1, spawn.Y1, spawn.X2, spawn.Y2), Is.EqualTo((ClassicJewelBundles.X, ClassicJewelBundles.Y, ClassicJewelBundles.X, ClassicJewelBundles.Y)));
        Assert.That(terrain.WalkMap[spawn.X1, spawn.Y1] && terrain.SafezoneMap[spawn.X1, spawn.Y1], Is.True);
        Assert.That(lorencia.MonsterSpawns.Where(s => s != spawn && s.MonsterDefinition?.IsActive is true).Any(s => s.X1 == spawn.X1 && s.Y1 == spawn.Y1), Is.False);
    }

    /// <summary>
    /// Tests that the jewel bundles update adds the Lahap spawn in Lorencia and the jewel mix of the Jewel of Creation
    /// to an existing database which lacks them, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task JewelBundlesUpdateIsRepeatableAsync()
    {
        var lahap = this._gameConfiguration.Monsters.Single(m => m.Number == 256);
        var lorencia = this._gameConfiguration.Maps.Single(m => m.Number == 0);
        lorencia.MonsterSpawns.Remove(lorencia.MonsterSpawns.Single(s => s.MonsterDefinition == lahap));
        var creationMix = this._gameConfiguration.JewelMixes.Single(m => m.SingleJewel is { Group: 14, Number: 22 });
        this._gameConfiguration.JewelMixes.Remove(creationMix);
        var mixCount = this._gameConfiguration.JewelMixes.Count;

        var update = new ClassicJewelBundlesUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var spawn = lorencia.MonsterSpawns.Single(s => s.MonsterDefinition == lahap);
        Assert.That((spawn.X1, spawn.Y1), Is.EqualTo((ClassicJewelBundles.X, ClassicJewelBundles.Y)));
        Assert.That(spawn.GetId(), Is.EqualTo(ClassicJewelBundles.GetSpawnId()));
        Assert.That(this._gameConfiguration.JewelMixes.Count, Is.EqualTo(mixCount + 1));
        var mix = this._gameConfiguration.JewelMixes.Single(m => m.SingleJewel is { Group: 14, Number: 22 });
        Assert.That(mix.Number, Is.EqualTo(3));
        Assert.That(mix.GetId(), Is.EqualTo(creationMix.GetId()));
        Assert.That(mix.MixedJewel, Is.Not.Null.And.Matches<ItemDefinition>(i => i.Group == 12 && i.Number == 137));
    }

    /// <summary>
    /// Tests that Lahap stands next to the Safety Guardians of Devias and Noria, that the first floor of the Lost Tower,
    /// Atlans and Tarkan have a Safety Guardian, Potion Girl Amy and Lahap next to the spawn gate where their warps arrive,
    /// and that each of them stands on a free, walkable safezone tile.
    /// </summary>
    [Test]
    public void NpcsStandAtTheVaultsAndHuntingMapEntrances()
    {
        const short safetyGuardian = 240;
        const short potionGirlAmy = 253;
        const short lahap = 256;
        var expectedSpawns = new (byte Map, short Npc, byte X, byte Y)[]
        {
            (2, lahap, 221, 63), // Devias
            (3, lahap, 175, 96), // Noria
            (4, safetyGuardian, 201, 76), // Lost Tower
            (4, lahap, 204, 76),
            (4, potionGirlAmy, 207, 76),
            (7, potionGirlAmy, 20, 17), // Atlans
            (7, safetyGuardian, 23, 17),
            (7, lahap, 26, 17),
            (8, safetyGuardian, 192, 72), // Tarkan
            (8, lahap, 195, 72),
            (8, potionGirlAmy, 198, 72),
        };

        static bool IsNear(MonsterSpawnArea spawn, byte x1, byte y1, byte x2, byte y2)
            => spawn.X1 >= x1 - 3 && spawn.X1 <= x2 + 3 && spawn.Y1 >= y1 - 3 && spawn.Y1 <= y2 + 3;

        foreach (var (mapNumber, npcNumber, x, y) in expectedSpawns)
        {
            var map = this._gameConfiguration.Maps.Single(m => m.Number == mapNumber && m.Discriminator == 0);
            var terrain = new GameMapTerrain(map);
            var spawn = map.MonsterSpawns.Single(s => s.MonsterDefinition?.Number == npcNumber && s.X1 == x && s.Y1 == y);
            var place = $"NPC {npcNumber} on map {mapNumber}";

            Assert.That(spawn.MonsterDefinition!.IsActive, Is.True, place);
            Assert.That((spawn.X2, spawn.Y2, spawn.Quantity, spawn.SpawnTrigger), Is.EqualTo((x, y, (short)1, SpawnTrigger.Automatic)), place);
            Assert.That(terrain.WalkMap[x, y] && terrain.SafezoneMap[x, y], Is.True, place);
            Assert.That(map.MonsterSpawns.Where(s => s != spawn && s.MonsterDefinition?.IsActive is true).Any(s => s.X1 == x && s.Y1 == y), Is.False, place);
            Assert.That(map.MonsterSpawns.Select(s => s.GetId()), Is.Unique, place);
            if (mapNumber is 2 or 3)
            {
                Assert.That(map.MonsterSpawns.Where(s => s.MonsterDefinition?.Number == safetyGuardian).Any(s => IsNear(s, x, y, x, y)), $"{place} stands next to the Safety Guardian");
            }
            else
            {
                Assert.That(map.ExitGates.Where(g => g.IsSpawnGate).Any(g => IsNear(spawn, g.X1, g.Y1, g.X2, g.Y2)), $"{place} stands next to the spawn gate");
            }
        }

        var devias = this._gameConfiguration.Maps.Single(m => m.Number == 2 && m.Discriminator == 0);
        Assert.That(devias.MonsterSpawns.Count(s => s.MonsterDefinition?.Number == lahap), Is.EqualTo(1), "the Lahap of Devias is moved, not doubled");
    }

    /// <summary>
    /// Tests that the map NPCs update moves the Lahap of Devias from where the Season 6 data places him and adds the
    /// missing NPC spawns to an existing database, also when it's applied twice. Version 1 of the update didn't add
    /// the NPCs of Tarkan, so a database which it updated lacks them, too.
    /// </summary>
    [Test]
    public async Task MapNpcsUpdateIsRepeatableAsync()
    {
        var lahap = this._gameConfiguration.Monsters.Single(m => m.Number == 256);
        var devias = this._gameConfiguration.Maps.Single(m => m.Number == 2 && m.Discriminator == 0);
        var lostTower = this._gameConfiguration.Maps.Single(m => m.Number == 4 && m.Discriminator == 0);
        var tarkan = this._gameConfiguration.Maps.Single(m => m.Number == 8 && m.Discriminator == 0);
        var deviasLahap = devias.MonsterSpawns.Single(s => s.MonsterDefinition == lahap);
        deviasLahap.X1 = deviasLahap.X2 = 193;
        deviasLahap.Y1 = deviasLahap.Y2 = 13;
        deviasLahap.Direction = Direction.SouthEast;
        var lostTowerIds = ClassicMapNpcs.Spawns.Where(s => s.MapNumber == 4).Select(s => s.GetId()).ToList();
        foreach (var spawn in lostTower.MonsterSpawns.Where(s => lostTowerIds.Contains(s.GetId())).ToList())
        {
            lostTower.MonsterSpawns.Remove(spawn);
        }

        var tarkanIds = ClassicMapNpcs.Spawns.Where(s => s.MapNumber == 8).Select(s => s.GetId()).ToList();
        foreach (var spawn in tarkan.MonsterSpawns.Where(s => tarkanIds.Contains(s.GetId())).ToList())
        {
            tarkan.MonsterSpawns.Remove(spawn);
        }

        var marlonId = ClassicMapNpcs.Spawns.Single(s => s.NpcNumber == 229).GetId();
        var marlon = this._gameConfiguration.Monsters.Single(m => m.Number == 229);
        var deviasMarlon = devias.MonsterSpawns.Single(s => s.GetId() == marlonId);
        deviasMarlon.SpawnTrigger = SpawnTrigger.Wandering;

        // A database which was created with the Season 6 spawns lets Marlon wander between Devias and Noria.
        var noria = this._gameConfiguration.Maps.Single(m => m.Number == 3 && m.Discriminator == 0);
        var noriaMarlon = this._context.CreateNew<MonsterSpawnArea>();
        noriaMarlon.SetGuid(3, 14);
        noriaMarlon.GameMap = noria;
        noriaMarlon.MonsterDefinition = marlon;
        noriaMarlon.SpawnTrigger = SpawnTrigger.Wandering;
        noriaMarlon.X1 = noriaMarlon.X2 = 169;
        noriaMarlon.Y1 = noriaMarlon.Y2 = 88;
        noria.MonsterSpawns.Add(noriaMarlon);

        var thompsonIds = ClassicMapNpcs.Spawns.Where(s => s.NpcNumber == 231).Select(s => s.GetId()).ToList();
        foreach (var spawn in this._gameConfiguration.Maps.SelectMany(m => m.MonsterSpawns.Where(s => thompsonIds.Contains(s.GetId())).Select(s => (Map: m, Spawn: s))).ToList())
        {
            spawn.Map.MonsterSpawns.Remove(spawn.Spawn);
        }

        var lostTowerSpawnCount = lostTower.MonsterSpawns.Count;
        var tarkanSpawnCount = tarkan.MonsterSpawns.Count;
        var deviasSpawnCount = devias.MonsterSpawns.Count;

        var update = new ClassicMapNpcsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(devias.MonsterSpawns.Single(s => s.MonsterDefinition == lahap), Is.SameAs(deviasLahap));
        Assert.That((deviasLahap.X1, deviasLahap.Y1, deviasLahap.X2, deviasLahap.Y2, deviasLahap.Direction), Is.EqualTo(((byte)221, (byte)63, (byte)221, (byte)63, Direction.South)));
        Assert.That(lostTower.MonsterSpawns.Count, Is.EqualTo(lostTowerSpawnCount + lostTowerIds.Count));
        Assert.That(tarkan.MonsterSpawns.Count, Is.EqualTo(tarkanSpawnCount + 3));
        Assert.That(devias.MonsterSpawns.Count, Is.EqualTo(deviasSpawnCount + 1), "Marlon isn't doubled, Thompson is added");
        Assert.That(thompsonIds, Has.Count.EqualTo(2));
        Assert.That(deviasMarlon.SpawnTrigger, Is.EqualTo(SpawnTrigger.Automatic), "Marlon doesn't wander");
        Assert.That(this._gameConfiguration.Maps.SelectMany(m => m.MonsterSpawns).Where(s => s.MonsterDefinition == marlon), Is.EquivalentTo(new[] { deviasMarlon }));
        foreach (var expected in ClassicMapNpcs.Spawns)
        {
            var map = this._gameConfiguration.Maps.Single(m => m.Number == expected.MapNumber && m.Discriminator == 0);
            var spawn = map.MonsterSpawns.Single(s => s.GetId() == expected.GetId());
            Assert.That(
                (spawn.MonsterDefinition?.Number, spawn.X1, spawn.Y1, spawn.X2, spawn.Y2, spawn.Direction, spawn.GameMap),
                Is.EqualTo(((short?)expected.NpcNumber, expected.X, expected.Y, expected.X, expected.Y, expected.Direction, map)));
        }
    }

    /// <summary>
    /// Tests that the Devil Square, the Blood Castle and the Team vs Team give only silver medals: 4 for the 1st place of the
    /// Devil Square, 3 for the winner of the Blood Castle and the best player of the winning Team vs Team team,
    /// and that there is no "/medals" chat command.
    /// </summary>
    [Test]
    public void EventsGiveSilverMedalsOnly()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MiniGameMedalsPlugIn).GUID);
        var configuration = plugIn.GetConfiguration<MiniGameMedalsConfiguration>(referenceHandler)!;
        var teamVsTeam = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamPlugIn).GUID)
            .GetConfiguration<MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamConfiguration>(referenceHandler)!;

        Assert.That(configuration.DevilSquareWinnerSilverMedals, Is.EqualTo(4));
        Assert.That(configuration.DevilSquareRunnerUpSilverMedals, Is.EqualTo(2));
        Assert.That(configuration.BloodCastleWinnerSilverMedals, Is.EqualTo(3));
        Assert.That(configuration.BloodCastlePartySilverMedals, Is.EqualTo(1));
        Assert.That(teamVsTeam.MostValuablePlayerSilverMedals, Is.EqualTo(3));
        Assert.That(teamVsTeam.WinnerSilverMedals, Is.EqualTo(1));
        Assert.That(this._gameConfiguration.PlugInConfigurations.Any(c => c.TypeId == ClassicSilverMedalRewardsUpdatePlugIn.RemovedMedalsChatCommandPlugInId), Is.False);
    }

    /// <summary>
    /// Tests that the silver medal rewards update sets the winner rewards of a configuration from before the update,
    /// keeps its other rewards, replaces the points of the Team vs Team by silver medals and keeps its other settings,
    /// removes the configuration of the former "/medals" chat command plugin, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task SilverMedalRewardsUpdateIsRepeatableAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var teamVsTeamPlugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamPlugIn).GUID);
        var originalTeamVsTeam = teamVsTeamPlugIn.CustomConfiguration;
        var teamVsTeam = teamVsTeamPlugIn.GetConfiguration<MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamConfiguration>(referenceHandler)!;

        // The silver medals of the Team vs Team read as 0 in a configuration from before the update.
        teamVsTeam.MostValuablePlayerSilverMedals = 0;
        teamVsTeam.WinnerSilverMedals = 0;
        teamVsTeam.MinimumPlayers = 6;
        teamVsTeamPlugIn.SetConfiguration(teamVsTeam, referenceHandler);

        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MiniGameMedalsPlugIn).GUID);
        var original = plugIn.CustomConfiguration;
        plugIn.CustomConfiguration = """
            {
              "$id": "",
              "DevilSquareRunnerUpSilverMedals": 5,
              "BloodCastlePartySilverMedals": 1,
              "KillsForSilverMedal": 50,
              "Offers": {
                "$id": "",
                "$values": [
                  { "$id": "", "Key": "box", "Name": "Box of Kundun +2", "GoldMedals": 1, "SilverMedals": 0, "ItemGroup": 14, "ItemNumber": 11, "ItemLevel": 9 }
                ]
              }
            }
            """;
        var removed = this._context.CreateNew<PlugInConfiguration>();
        removed.TypeId = ClassicSilverMedalRewardsUpdatePlugIn.RemovedMedalsChatCommandPlugInId;
        removed.IsActive = true;
        this._gameConfiguration.PlugInConfigurations.Add(removed);
        var count = this._gameConfiguration.PlugInConfigurations.Count;

        try
        {
            var update = new ClassicSilverMedalRewardsUpdatePlugIn();
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            var afterFirst = plugIn.CustomConfiguration;
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

            var configuration = plugIn.GetConfiguration<MiniGameMedalsConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
            Assert.That(configuration.DevilSquareWinnerSilverMedals, Is.EqualTo(4));
            Assert.That(configuration.BloodCastleWinnerSilverMedals, Is.EqualTo(3));
            Assert.That(configuration.DevilSquareRunnerUpSilverMedals, Is.EqualTo(5), "a customized reward is kept");
            Assert.That(plugIn.CustomConfiguration, Does.Not.Contain("Offers"));
            Assert.That(plugIn.CustomConfiguration, Is.EqualTo(afterFirst));
            Assert.That(this._gameConfiguration.PlugInConfigurations, Does.Not.Contain(removed));
            Assert.That(this._gameConfiguration.PlugInConfigurations, Has.Count.EqualTo(count - 1));

            var updatedTeamVsTeam = teamVsTeamPlugIn.GetConfiguration<MUnique.OpenMU.GameLogic.TeamVsTeam.TeamVsTeamConfiguration>(referenceHandler)!;
            Assert.That(updatedTeamVsTeam.MostValuablePlayerSilverMedals, Is.EqualTo(3));
            Assert.That(updatedTeamVsTeam.WinnerSilverMedals, Is.EqualTo(1));
            Assert.That(updatedTeamVsTeam.MinimumPlayers, Is.EqualTo(6), "a customized setting is kept");
            Assert.That(updatedTeamVsTeam.Timetable, Is.EqualTo(ClassicEvents.TeamVsTeamTimes));
        }
        finally
        {
            plugIn.CustomConfiguration = original;
            teamVsTeamPlugIn.CustomConfiguration = originalTeamVsTeam;
        }
    }

    /// <summary>
    /// Tests that Aida is open with its NPCs and one Hell Maine, without the NPCs of the Jewel of Harmony, that all of its
    /// farm spots can be reached on foot, and that only the red monsters of its second part rarely drop the high sets.
    /// </summary>
    [Test]
    public void AidaIsOpen()
    {
        this.AssertAidaIsOpen();
    }

    /// <summary>
    /// Tests that the update opens Aida on an existing classic database where it's closed, that it changes nothing on the
    /// other maps, whose spawns and excellent drop levels were changed by hand, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task AidaUpdateKeepsOtherMapsAsync()
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var aida = this._gameConfiguration.Maps.Single(m => m.Number == 33);
        var icarus = this._gameConfiguration.Maps.Single(m => m.Number == 10);
        var excellentDropLevels = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.MapExcellentDropLevelsPlugIn).GUID);
        var originalDropLevels = excellentDropLevels.CustomConfiguration;
        var bossRules = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn).GUID);
        var originalBossRules = bossRules.CustomConfiguration;
        var pvpSpots = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpSpotsPlugIn).GUID);
        var originalPvpSpots = pvpSpots.CustomConfiguration;
        var spawnIds = aida.MonsterSpawns.Select(s => s.GetId()).ToHashSet();
        var removedIcarusSpots = icarus.MonsterSpawns.Where(ClassicFarmSpots.IsFarmSpot).Skip(18).ToList();
        try
        {
            // The state of the live server before the update.
            aida.IsActive = false;
            this._gameConfiguration.WarpList.Single(w => w.Index == 27).IsWarpable = true;
            foreach (var monster in this._gameConfiguration.Monsters.Where(m => m.Number is >= 549 and <= 552))
            {
                monster.IsActive = false;
            }

            var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicAida.GetHighSetDropGroupId());
            foreach (var monster in this._gameConfiguration.Monsters.Where(m => m.DropItemGroups.Contains(dropGroup)))
            {
                monster.DropItemGroups.Remove(dropGroup);
            }

            this._gameConfiguration.DropItemGroups.Remove(dropGroup);
            foreach (var spawn in aida.MonsterSpawns.Where(s => ClassicFarmSpots.IsFarmSpot(s) || s.MonsterDefinition!.ObjectKind != NpcObjectKind.Monster).ToList())
            {
                aida.MonsterSpawns.Remove(spawn);
            }

            aida.MonsterSpawns.Remove(aida.MonsterSpawns.Single(s => s.MonsterDefinition!.Number == 309));
            foreach (var bossDrop in aida.DropItemGroups.Where(g => g.Monster?.Number == 309 && g.PossibleItems.All(i => i is { Group: 14, Number: 11 })).ToList())
            {
                aida.DropItemGroups.Remove(bossDrop);
            }

            var bossConfiguration = bossRules.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration>(referenceHandler)!;
            bossConfiguration.MaxDamage = 8_000;
            bossConfiguration.Bosses.Remove(bossConfiguration.Bosses.Single(b => b.MapNumber == 33));
            bossRules.SetConfiguration(bossConfiguration, referenceHandler);
            var pvpConfiguration = pvpSpots.GetConfiguration<MUnique.OpenMU.GameLogic.PvP.PvpSpotsConfiguration>(referenceHandler)!;
            pvpConfiguration.Spots.Remove(pvpConfiguration.Spots.Single(s => s.MapNumber == 33));
            pvpConfiguration.Spots.First().X1 = 40;
            pvpSpots.SetConfiguration(pvpConfiguration, referenceHandler);

            foreach (var (number, monster, x, y) in new (short, short, byte, byte)[] { (1, 369, 78, 13), (2, 370, 86, 13), (500, 309, 108, 147), (501, 309, 112, 47), (502, 309, 123, 103) })
            {
                var spawn = this._context.CreateNew<MonsterSpawnArea>();
                spawn.SetGuid(33, number);
                spawn.GameMap = aida;
                spawn.MonsterDefinition = this._gameConfiguration.Monsters.Single(m => m.Number == monster);
                spawn.X1 = spawn.X2 = x;
                spawn.Y1 = spawn.Y2 = y;
                spawn.Quantity = 1;
                aida.MonsterSpawns.Add(spawn);
            }

            excellentDropLevels.CustomConfiguration = """{ "$id": "", "Maps": { "$id": "", "$values": [ { "$id": "", "MapNumber": 8, "MinimumDropLevel": 51, "MaximumDropLevel": 69 } ] } }""";
            foreach (var spot in removedIcarusSpots)
            {
                icarus.MonsterSpawns.Remove(spot);
            }

            var otherMaps = DescribeOtherMaps();
            var update = new ClassicAidaUpdatePlugIn();
            var update2 = new ClassicAida2UpdatePlugIn();
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
                if (run == 0)
                {
                    Assert.That(aida.MonsterSpawns.Where(ClassicFarmSpots.IsAida2Spot), Is.Empty, "the second part is opened by its own update");
                    Assert.That(this._gameConfiguration.WarpList.Single(w => w.Index == 27).IsWarpable, Is.False);
                }

                await update2.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

                this.AssertAidaIsOpen();
                Assert.That(aida.MonsterSpawns.Select(s => s.GetId()), Is.EquivalentTo(spawnIds), "the same as in a new database");
                Assert.That(DescribeOtherMaps(), Is.EqualTo(otherMaps));
                var levels = excellentDropLevels.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MapExcellentDropLevelsConfiguration>(referenceHandler)!;
                Assert.That(levels.Maps.Select(m => (m.MapNumber, m.MinimumDropLevel, m.MaximumDropLevel)), Is.EqualTo(new (short, int, int)[] { (8, 51, 69), (33, 50, 69) }));
                Assert.That(bossRules.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration>(referenceHandler)!.MaxDamage, Is.EqualTo(8_000), "changed by hand");
                var updatedSpots = pvpSpots.GetConfiguration<MUnique.OpenMU.GameLogic.PvP.PvpSpotsConfiguration>(referenceHandler)!.Spots;
                Assert.That(updatedSpots, Has.Count.EqualTo(22));
                Assert.That(updatedSpots.First().X1, Is.EqualTo(40), "changed by hand");
            }
        }
        finally
        {
            excellentDropLevels.CustomConfiguration = originalDropLevels;
            bossRules.CustomConfiguration = originalBossRules;
            pvpSpots.CustomConfiguration = originalPvpSpots;
            foreach (var spot in removedIcarusSpots)
            {
                icarus.MonsterSpawns.Add(spot);
            }
        }

        List<string> DescribeOtherMaps() => this._gameConfiguration.Maps.Where(m => m != aida)
            .SelectMany(m => m.MonsterSpawns.Select(s => $"{m.Number}/{m.Discriminator} {m.IsActive} {s.GetId()} {s.MonsterDefinition?.Number} {s.Quantity} {s.X1} {s.Y1} {s.X2} {s.Y2}")
                .Append($"{m.Number}/{m.Discriminator} {m.IsActive} {string.Join(",", m.DropItemGroups.Select(g => g.GetId()))}"))
            .ToList();
    }

    private void AssertAidaIsOpen()
    {
        var aida = this._gameConfiguration.Maps.Single(m => m.Number == 33);
        Assert.That(aida.IsActive, Is.True);
        var numbers = aida.MonsterSpawns.Select(s => (int)s.MonsterDefinition!.Number).ToList();
        Assert.That(numbers, Has.None.AnyOf(369, 370), "Osbourne, Jerridon");
        Assert.That(aida.MonsterSpawns.Where(s => s.MonsterDefinition!.ObjectKind != NpcObjectKind.Monster).Select(s => (int)s.MonsterDefinition!.Number), Is.EquivalentTo(new[] { 240, 253, 256 }));

        var terrain = new GameMapTerrain(aida);
        var arrival = aida.ExitGates.Single(g => g.IsSpawnGate);
        var reached = GetReachableTiles(terrain, (arrival.X1, arrival.Y1));
        foreach (var npc in aida.MonsterSpawns.Where(s => s.MonsterDefinition!.ObjectKind != NpcObjectKind.Monster))
        {
            Assert.That(terrain.SafezoneMap[npc.X1, npc.Y1] && reached.Contains((npc.X1, npc.Y1)), Is.True, $"{npc.MonsterDefinition!.Designation} in the safezone");
        }

        var spots = aida.MonsterSpawns.Where(s => ClassicFarmSpots.IsFarmSpot(s) && !ClassicFarmSpots.IsAida2Spot(s)).ToList();
        Assert.That(spots, Has.Count.EqualTo(ClassicFarmSpots.SpotsPerMap));
        Assert.That(spots.Select(s => (int)s.MonsterDefinition!.Number).Distinct(), Is.EquivalentTo(new[] { 304, 305, 306, 307, 308 }));
        Assert.That(spots.Select(s => ((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2)), Has.All.Matches<(int X, int Y)>(reached.Contains));

        this.AssertHellMaineOfAida(aida, reached, spots);

        var dropGroup = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicAida.GetHighSetDropGroupId());
        Assert.That(this._gameConfiguration.Maps.Where(m => m.DropItemGroups.Contains(dropGroup)), Is.Empty, "from a group of the map, monsters only drop items up to their own level");
        Assert.That(this._gameConfiguration.Monsters.Where(m => m.DropItemGroups.Contains(dropGroup)).Select(m => (int)m.Number), Is.EquivalentTo(new[] { 549, 550, 551, 552 }));
        Assert.That(this._gameConfiguration.Monsters.SelectMany(m => m.DropItemGroups).Count(g => g == dropGroup), Is.EqualTo(4), "once per monster");
        var monsterMaps = this._gameConfiguration.Maps.Where(m => m.MonsterSpawns.Any(s => s.MonsterDefinition!.DropItemGroups.Contains(dropGroup)));
        Assert.That(monsterMaps, Is.EqualTo(new[] { aida }));
        Assert.That(dropGroup.Chance, Is.EqualTo(0.0001));
        Assert.That(dropGroup.ItemType, Is.EqualTo(SpecialItemType.Excellent));
        Assert.That(dropGroup.PossibleItems, Has.Count.EqualTo(47), "10 sets of 5 pieces, but the 3 sets of the Magic Gladiator have no helm");
        Assert.That(dropGroup.PossibleItems, Has.All.Matches<ItemDefinition>(i => i.IsActive && i.Group is >= 7 and <= 11 && i.Number is >= 15 and <= 24 && i.MaximumSockets == 0));

        var warps = this._gameConfiguration.WarpList.Where(w => w.Gate?.Map == aida).ToList();
        Assert.That(warps.Where(w => w.IsWarpable).Select(w => (w.Index, w.LevelRequirement, w.Gate!)), Is.EqualTo(new[] { (25, 150, arrival), (27, 150, aida.ExitGates.Single(g => g.X1 == 186 && g.Y1 == 173)) }));
    }

    /// <summary>
    /// Tests that the second part of Aida is open with its own monsters and farm spots, and that these monsters drop
    /// the same as their counterparts in the first part, and additionally the high sets.
    /// </summary>
    [Test]
    public void Aida2IsOpen()
    {
        this.AssertAida2IsOpen();
    }

    /// <summary>
    /// Tests that the update opens the second part of Aida on an existing classic database which has only the first part,
    /// that it changes nothing else, even if the spots of the first part were changed by hand, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task Aida2UpdateKeepsFirstPartAsync()
    {
        var aida = this._gameConfiguration.Maps.Single(m => m.Number == 33);
        var monsters = this._gameConfiguration.Monsters.Where(m => m.Number is >= 549 and <= 552).ToList();
        var highSets = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicAida.GetHighSetDropGroupId());
        var dropLevelsTypeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.MonsterDropLevelsPlugIn).GUID;
        var aida2Spots = aida.MonsterSpawns.Where(ClassicFarmSpots.IsAida2Spot).Select(DescribeSpawn).ToList();
        var changedSpot = aida.MonsterSpawns.First(s => ClassicFarmSpots.IsFarmSpot(s) && !ClassicFarmSpots.IsAida2Spot(s) && s.Y1 < 100);

        // The state of the live server before the update.
        foreach (var monster in monsters)
        {
            monster.IsActive = false;
            monster.DropItemGroups.Remove(highSets);
        }

        monsters.Single(m => m.Number == 549).RespawnDelay = TimeSpan.FromSeconds(8);
        this._gameConfiguration.WarpList.Single(w => w.Index == 27).IsWarpable = false;
        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == dropLevelsTypeId));
        foreach (var spawn in aida.MonsterSpawns.Where(ClassicFarmSpots.IsAida2Spot).ToList())
        {
            aida.MonsterSpawns.Remove(spawn);
        }

        changedSpot.Quantity = 5;
        try
        {
            var others = DescribeOthers();
            var update = new ClassicAida2UpdatePlugIn();
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

                this.AssertAida2IsOpen();
                Assert.That(aida.MonsterSpawns.Where(ClassicFarmSpots.IsAida2Spot).Select(DescribeSpawn), Is.EquivalentTo(aida2Spots), "the same as in a new database");
                Assert.That(DescribeOthers(), Is.EqualTo(others));
            }
        }
        finally
        {
            changedSpot.Quantity = ClassicFarmSpots.MonstersPerSpot;
        }

        string DescribeSpawn(MonsterSpawnArea s) => $"{s.GetId()} {s.MonsterDefinition?.Number} {s.Quantity} {s.X1} {s.Y1} {s.X2} {s.Y2}";

        List<string> DescribeOthers() => this._gameConfiguration.Maps
            .SelectMany(m => m.MonsterSpawns.Where(s => !ClassicFarmSpots.IsAida2Spot(s)).Select(s => $"{m.Number}/{m.Discriminator} {m.IsActive} {DescribeSpawn(s)}")
                .Append($"{m.Number}/{m.Discriminator} {m.IsActive} {string.Join(",", m.DropItemGroups.Select(g => g.GetId()))}"))
            .Concat(this._gameConfiguration.Monsters.Except(monsters).Select(m => $"{m.Number} {m.IsActive} {m.RespawnDelay} {m.MoveRange} {m.DropItemGroups.Count}"))
            .Concat(this._gameConfiguration.WarpList.Where(w => w.Index != 27).Select(w => $"{w.Index} {w.IsWarpable}"))
            .Concat(this._gameConfiguration.PlugInConfigurations.Where(c => c.TypeId != dropLevelsTypeId).Select(c => $"{c.TypeId} {c.IsActive} {c.CustomConfiguration}"))
            .ToList();
    }

    private void AssertAida2IsOpen()
    {
        var aida = this._gameConfiguration.Maps.Single(m => m.Number == 33);
        var arrival = this._gameConfiguration.WarpList.Single(w => w.Index == 27 && w.IsWarpable).Gate!;
        Assert.That(arrival.Map, Is.EqualTo(aida));
        var terrain = new GameMapTerrain(aida);
        var reached = GetReachableTiles(terrain, (arrival.X1, arrival.Y1));

        var monsters = this._gameConfiguration.Monsters.Where(m => m.Number is >= 549 and <= 552).ToList();
        Assert.That(monsters, Has.Count.EqualTo(4));
        Assert.That(monsters, Has.All.Matches<MonsterDefinition>(m => m.IsActive && m.RespawnDelay == TimeSpan.FromSeconds(10) && m.MoveRange == 0));
        Assert.That(aida.MonsterSpawns.Count(s => monsters.Contains(s.MonsterDefinition!) && !ClassicFarmSpots.IsFarmSpot(s)), Is.EqualTo(98), "the original single monsters");

        var spots = aida.MonsterSpawns.Where(ClassicFarmSpots.IsAida2Spot).ToList();
        foreach (var spot in spots)
        {
            TestContext.Out.WriteLine($"{spot.MonsterDefinition!.Designation.ValueInNeutralLanguage} at {(spot.X1 + spot.X2) / 2}/{(spot.Y1 + spot.Y2) / 2}");
        }

        Assert.That(spots, Has.Count.EqualTo(ClassicFarmSpots.SpotsPerMap));
        Assert.That(spots.Select(s => (int)s.MonsterDefinition!.Number).Distinct(), Is.EquivalentTo(new[] { 549, 550, 551, 552 }));
        Assert.That(spots.Select(s => ((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2)), Has.All.Matches<(int X, int Y)>(reached.Contains));
        Assert.That(
            spots.Min(s => Math.Max(Math.Abs(((s.X1 + s.X2) / 2) - 188), Math.Abs(((s.Y1 + s.Y2) / 2) - 175))),
            Is.GreaterThan(monsters.Max(m => m.ViewRange)),
            "nobody is attacked by a farm spot on arrival");

        // The same drops as the counterparts in the first part, and additionally the high sets.
        var highSets = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicAida.GetHighSetDropGroupId());
        var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.MonsterDropLevelsPlugIn).GUID);
        Assert.That(plugIn.IsActive, Is.True);
        var dropLevels = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MonsterDropLevelsConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(dropLevels.Monsters.Select(m => ((int)m.MonsterNumber, m.DropLevel)), Is.EquivalentTo(new[] { (549, 74), (550, 78), (551, 84), (552, 94) }));
        foreach (var (number, counterpartNumber) in new[] { (549, 307), (550, 306), (551, 305), (552, 304) })
        {
            var monster = monsters.Single(m => m.Number == number);
            var counterpart = this._gameConfiguration.Monsters.Single(m => m.Number == counterpartNumber);
            Assert.That(monster.DropItemGroups, Is.EquivalentTo(counterpart.DropItemGroups.Append(highSets)));
            Assert.That(monster.NumberOfMaximumItemDrops, Is.EqualTo(counterpart.NumberOfMaximumItemDrops));
            Assert.That(dropLevels.Monsters.Single(m => m.MonsterNumber == number).DropLevel, Is.EqualTo((int)counterpart[Stats.Level]), counterpart.Designation.ValueInNeutralLanguage);
        }

        Assert.That(this._gameConfiguration.Maps.SelectMany(m => m.DropItemGroups).Select(g => g.Monster?.Number), Has.None.AnyOf((short)549, (short)550, (short)551, (short)552));
    }

    /// <summary>
    /// Tests that the update leaves the high sets to the red monsters of Aida 2, that it puts the removed Hell Maine back with its
    /// original identifier, that the monsters of Aida stand still, that it changes nothing else, even if other spawns were removed by hand,
    /// and that applying it again changes nothing.
    /// </summary>
    /// <param name="hellMaineRemoved">If set to <c>true</c>, Hell Maine was removed from Aida.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AidaRedMonstersUpdateKeepsOtherSpawnsAsync(bool hellMaineRemoved)
    {
        var aida = this._gameConfiguration.Maps.Single(m => m.Number == 33);
        var highSets = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicAida.GetHighSetDropGroupId());
        var firstPart = this._gameConfiguration.Monsters.Where(m => m.Number is >= 304 and <= 308).ToList();
        var hellMaine = aida.MonsterSpawns.Single(s => s.MonsterDefinition!.Number == 309);
        var hellMaineId = hellMaine.GetId();
        var removedSpawns = aida.MonsterSpawns.Where(s => s.MonsterDefinition!.ObjectKind == NpcObjectKind.Monster && s != hellMaine && !ClassicFarmSpots.IsFarmSpot(s)).ToList();
        var description = highSets.Description;

        // The state of the live server before the update.
        foreach (var monster in firstPart)
        {
            monster.DropItemGroups.Add(highSets);
            monster.MoveRange = 3;
        }

        foreach (var spawn in removedSpawns)
        {
            aida.MonsterSpawns.Remove(spawn);
        }

        if (hellMaineRemoved)
        {
            aida.MonsterSpawns.Remove(hellMaine);
        }

        try
        {
            highSets.Description = "old";
            var others = DescribeOthers();
            Assert.That(removedSpawns, Is.Not.Empty);
            var update = new ClassicAidaRedMonstersUpdatePlugIn();
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

                Assert.That(this._gameConfiguration.Monsters.Where(m => m.DropItemGroups.Contains(highSets)).Select(m => (int)m.Number), Is.EquivalentTo(new[] { 549, 550, 551, 552 }));
                Assert.That(highSets.Description, Is.EqualTo(description));
                var restored = aida.MonsterSpawns.Single(s => s.MonsterDefinition!.Number == 309);
                Assert.That(restored.GetId(), Is.EqualTo(hellMaineId), "the saved respawn time belongs to this identifier");
                Assert.That((restored.X1, restored.Y1, restored.X2, restored.Y2, restored.Quantity), Is.EqualTo(((byte)108, (byte)147, (byte)108, (byte)147, (short)1)));
                Assert.That((restored.SpawnTrigger, restored.Direction), Is.EqualTo((hellMaine.SpawnTrigger, hellMaine.Direction)));
                Assert.That(restored.GameMap, Is.SameAs(aida));
                Assert.That(aida.MonsterSpawns.Select(s => s.MonsterDefinition!).Where(m => m.ObjectKind == NpcObjectKind.Monster).Select(m => (int)m.MoveRange), Has.All.EqualTo(0));
                Assert.That(DescribeOthers(), Is.EqualTo(others));
            }
        }
        finally
        {
            foreach (var spawn in removedSpawns)
            {
                aida.MonsterSpawns.Add(spawn);
            }
        }

        List<string> DescribeOthers() => this._gameConfiguration.Maps
            .SelectMany(m => m.MonsterSpawns.Where(s => m != aida || s.MonsterDefinition!.Number != 309).Select(s => $"{m.Number}/{m.Discriminator} {m.IsActive} {s.GetId()} {s.MonsterDefinition?.Number} {s.Quantity} {s.X1} {s.Y1} {s.X2} {s.Y2}")
                .Append($"{m.Number}/{m.Discriminator} {m.IsActive} {string.Join(",", m.DropItemGroups.Select(g => g.GetId()))}"))
            .Concat(this._gameConfiguration.Monsters.Except(firstPart).Select(m => $"{m.Number} {m.IsActive} {m.RespawnDelay} {m.MoveRange} {string.Join(",", m.DropItemGroups.Select(g => g.GetId()))}"))
            .Concat(this._gameConfiguration.PlugInConfigurations.Select(c => $"{c.TypeId} {c.IsActive} {c.CustomConfiguration}"))
            .ToList();
    }

    private void AssertHellMaineOfAida(GameMapDefinition aida, HashSet<(int X, int Y)> reached, List<MonsterSpawnArea> farmSpots)
    {
        var referenceHandler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6);
        var spawn = aida.MonsterSpawns.Single(s => s.MonsterDefinition!.Number == 309);
        var boss = spawn.MonsterDefinition!;
        Assert.That((spawn.X1, spawn.Y1, spawn.X2, spawn.Y2, spawn.Quantity), Is.EqualTo(((byte)108, (byte)147, (byte)108, (byte)147, (short)1)));
        Assert.That(reached, Does.Contain((108, 147)));
        Assert.That(arena.MonsterSpawns.Single(s => s.MonsterDefinition!.Number == 309).MonsterDefinition, Is.SameAs(boss), "the one in the Arena stays");
        Assert.That((boss.IsActive, boss.RespawnDelay), Is.EqualTo((true, TimeSpan.FromMinutes(240))));

        // The same prizes as in the Arena: the box and six medals.
        var drops = aida.DropItemGroups.Where(g => g.Monster == boss && g.PossibleItems.All(i => i is { Group: 14, Number: 11 })).ToList();
        Assert.That(drops.Select(g => (int?)g.ItemLevel).Order(), Is.EqualTo(new int?[] { 5, 5, 5, 5, 5, 5, 12 }));
        Assert.That(drops, Is.EquivalentTo(arena.DropItemGroups.Where(g => g.Monster == boss && g.PossibleItems.All(i => i is { Group: 14, Number: 11 }))));

        var bossRules = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn).GUID);
        Assert.That(
            bossRules.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration>(referenceHandler)!.Bosses.Where(b => b.MonsterNumber == 309).Select(b => (int?)b.MapNumber),
            Is.EquivalentTo(new int?[] { 6, 33 }));

        var pvpSpots = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpSpotsPlugIn).GUID);
        var pvpSpot = pvpSpots.GetConfiguration<MUnique.OpenMU.GameLogic.PvP.PvpSpotsConfiguration>(referenceHandler)!.Spots.Single(s => s.MapNumber == 33);
        Assert.That(spawn.X1 >= pvpSpot.X1 && spawn.X1 <= pvpSpot.X2 && spawn.Y1 >= pvpSpot.Y1 && spawn.Y1 <= pvpSpot.Y2, Is.True);
        Assert.That(farmSpots, Has.None.Matches<MonsterSpawnArea>(s => s.X2 >= pvpSpot.X1 && s.X1 <= pvpSpot.X2 && s.Y2 >= pvpSpot.Y1 && s.Y1 <= pvpSpot.Y2), "nobody gets killed by players at a farm spot");
        Assert.That(
            farmSpots.Min(s => Math.Max(Math.Abs(((s.X1 + s.X2) / 2) - spawn.X1), Math.Abs(((s.Y1 + s.Y2) / 2) - spawn.Y1))),
            Is.GreaterThan(boss.ViewRange),
            "the boss doesn't see the players at the farm spots");
    }

    private static HashSet<(int X, int Y)> GetReachableTiles(GameMapTerrain terrain, (int X, int Y) start)
    {
        var reached = new HashSet<(int X, int Y)> { start };
        var queue = new Queue<(int X, int Y)>(reached);
        while (queue.TryDequeue(out var tile))
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    var next = (X: tile.X + dx, Y: tile.Y + dy);
                    if (next.X is >= 0 and < 256 && next.Y is >= 0 and < 256 && terrain.WalkMap[next.X, next.Y] && reached.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }

        return reached;
    }

    /// <summary>
    /// Tests that every map from Lorencia to Icarus, and Aida, has 35 farm spots with 8 monsters on a tiny square
    /// of walkable tiles outside of the safezone, apart from each other.
    /// </summary>
    [Test]
    public void FarmSpotsAreOnWalkableSquares()
    {
        foreach (var mapNumber in ClassicFarmSpots.MapNumbers)
        {
            var map = this._gameConfiguration.Maps.Single(m => m.Number == mapNumber && m.Discriminator == 0);
            var terrain = new GameMapTerrain(map);
            var spots = map.MonsterSpawns.Where(s => ClassicFarmSpots.IsFarmSpot(s) && !ClassicFarmSpots.IsFixedSpot(s)).ToList();

            // Aida has two parts with their own spots.
            Assert.That(spots, Has.Count.EqualTo(ClassicFarmSpots.SpotsPerMap * (mapNumber == ClassicAida.MapNumber ? 2 : 1)), map.Name.ValueInNeutralLanguage);
            Assert.That(spots.Select(s => s.MonsterDefinition).Distinct().Count(), Is.GreaterThan(1), map.Name.ValueInNeutralLanguage);
            foreach (var (a, b) in spots.SelectMany((a, i) => spots.Skip(i + 1).Select(b => (a, b))))
            {
                var dx = (a.X1 + a.X2 - b.X1 - b.X2) / 2.0;
                var dy = (a.Y1 + a.Y2 - b.Y1 - b.Y2) / 2.0;
                Assert.That(Math.Sqrt((dx * dx) + (dy * dy)), Is.GreaterThanOrEqualTo(ClassicFarmSpots.MinimumDistanceBetweenSpots));
            }

            foreach (var spot in spots)
            {
                TestContext.Out.WriteLine($"{map.Name.ValueInNeutralLanguage}: {spot.MonsterDefinition!.Designation.ValueInNeutralLanguage} ({spot.MonsterDefinition.Number}) x {spot.Quantity} at {(spot.X1 + spot.X2) / 2}/{(spot.Y1 + spot.Y2) / 2}");
                Assert.That(spot.MonsterDefinition.IsActive, Is.True);
                Assert.That(spot.Quantity, Is.EqualTo(ClassicFarmSpots.MonstersPerSpot));
                Assert.That(spot.X2 - spot.X1, Is.EqualTo(2 * ClassicFarmSpots.Radius));
                var free = 0;
                for (var x = spot.X1; x <= spot.X2; x++)
                {
                    for (var y = spot.Y1; y <= spot.Y2; y++)
                    {
                        free += terrain.WalkMap[x, y] && !terrain.SafezoneMap[x, y] ? 1 : 0;
                    }
                }

                Assert.That(free, Is.GreaterThanOrEqualTo(ClassicFarmSpots.MinimumFreeTiles));
            }
        }
    }

    /// <summary>
    /// Tests that the hand-picked farm spots exist with their monster on walkable tiles.
    /// </summary>
    [Test]
    public void FixedFarmSpotsAreOnWalkableTiles()
    {
        foreach (var fixedSpot in ClassicFarmSpots.FixedSpots)
        {
            var map = this._gameConfiguration.Maps.Single(m => m.Number == fixedSpot.MapNumber && m.Discriminator == 0);
            var terrain = new GameMapTerrain(map);
            var spot = map.MonsterSpawns.Single(s => ClassicFarmSpots.IsFixedSpot(s) && s.X1 + ClassicFarmSpots.Radius == fixedSpot.X && s.Y1 + ClassicFarmSpots.Radius == fixedSpot.Y);
            Assert.That(spot.MonsterDefinition!.Number, Is.EqualTo(fixedSpot.MonsterNumber));
            Assert.That(spot.Quantity, Is.EqualTo(ClassicFarmSpots.MonstersPerSpot));
            var free = 0;
            for (var x = spot.X1; x <= spot.X2; x++)
            {
                for (var y = spot.Y1; y <= spot.Y2; y++)
                {
                    free += terrain.WalkMap[x, y] && !terrain.SafezoneMap[x, y] ? 1 : 0;
                }
            }

            TestContext.Out.WriteLine($"{map.Name.ValueInNeutralLanguage}: {spot.MonsterDefinition.Designation.ValueInNeutralLanguage} at {fixedSpot.X}/{fixedSpot.Y}: {free} free tiles");
            Assert.That(free, Is.GreaterThan(0), $"{fixedSpot}");
        }
    }

    /// <summary>
    /// Tests that Arena farm spots use normal monsters and leave space around Hell Maine.
    /// </summary>
    [Test]
    public void ArenaFarmSpotsLeaveRoomForHellMaine()
    {
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6 && m.Discriminator == 0);
        var hellMaine = arena.MonsterSpawns.Single(s => s.MonsterDefinition?.Number == 309);
        var spots = arena.MonsterSpawns.Where(ClassicFarmSpots.IsFarmSpot).ToList();
        var terrain = new GameMapTerrain(arena);

        Assert.That(spots, Has.Count.EqualTo(25));
        Assert.That(spots.Select(s => s.MonsterDefinition!.Number).Distinct(), Is.EquivalentTo(new short[] { 45, 47, 48, 57, 58, 60, 61, 62, 69, 70, 71, 72, 73, 74, 75 }));
        foreach (var spot in spots)
        {
            Assert.That(spot.MonsterDefinition!.IsActive, Is.True);
            Assert.That(spot.WaveNumber, Is.Zero);
            Assert.That(spot.SpawnTrigger, Is.EqualTo(SpawnTrigger.Automatic));
            for (var x = (int)spot.X1; x <= spot.X2; x++)
            {
                for (var y = (int)spot.Y1; y <= spot.Y2; y++)
                {
                    Assert.That(terrain.WalkMap[x, y] && !terrain.SafezoneMap[x, y], Is.True, $"{x}/{y}");
                    var dx = x - hellMaine.X1;
                    var dy = y - hellMaine.Y1;
                    Assert.That((dx * dx) + (dy * dy), Is.GreaterThanOrEqualTo(20 * 20), $"{x}/{y}");
                }
            }
        }
    }

    /// <summary>
    /// Tests that each of the walled Arena pens can be reached on foot from the place where players arrive in the Arena.
    /// </summary>
    [Test]
    public void ArenaPensCanBeEntered()
    {
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6 && m.Discriminator == 0);
        AssertArenaPensCanBeEntered(arena);
    }

    /// <summary>
    /// Tests that the update opens the entrances into the Arena pens on an existing classic database
    /// which still has the original terrain, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async Task UpdateOpensArenaPenEntrancesAsync()
    {
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6 && m.Discriminator == 0);
        var original = arena.TerrainData!.ToArray();
        foreach (var tile in ClassicArenaPens.EntranceTiles)
        {
            original[ClassicArenaPens.GetOffset(tile)] |= (byte)TerrainAttributeType.Blocked;
        }

        arena.TerrainData = original;
        var previousWarp = this._gameConfiguration.WarpList.Single(w => w.Gate?.Map == arena).Gate!;
        previousWarp.IsSpawnGate = true;
        arena.ExitGates.Remove(arena.ExitGates.Single(g => g.X1 == 62 && g.Y1 == 121));
        Assert.That(new GameMapTerrain(arena).WalkMap[53, 39], Is.False);

        var update = new ClassicArenaPenEntrancesUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        var updated = arena.TerrainData;
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(arena.TerrainData, Is.SameAs(updated));
        Assert.That(arena.ExitGates.Count(g => g.IsSpawnGate), Is.EqualTo(1));
        Assert.That(arena.ExitGates.Single(g => g.IsSpawnGate), Has.Property("X1").EqualTo(62).And.Property("Y1").EqualTo(121));
        Assert.That(previousWarp.IsSpawnGate, Is.False);
        AssertArenaPensCanBeEntered(arena);
    }

    /// <summary>
    /// Tests that the farm spot update adds the spots once, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task FarmSpotsUpdateIsRepeatableAsync()
    {
        var lorencia = this._gameConfiguration.Maps.Single(m => m.Number == 0);
        var lorenciaSpot = lorencia.MonsterSpawns.First(ClassicFarmSpots.IsFarmSpot);
        var arena = this._gameConfiguration.Maps.Single(m => m.Number == 6 && m.Discriminator == 0);
        var arenaSpots = arena.MonsterSpawns.Where(ClassicFarmSpots.IsFarmSpot).ToList();
        var arenaSpotIds = arenaSpots.Select(s => s.GetId()).ToList();
        foreach (var spot in arenaSpots)
        {
            arena.MonsterSpawns.Remove(spot);
        }

        var count = this._gameConfiguration.Maps.Sum(m => m.MonsterSpawns.Count);

        var update = new ClassicFarmSpotsUpdatePlugIn();
        var updates = await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false);
        var installed = updates.Single(u => u.Key == update.Key);
        installed.Version = 3;
        var originalQuantity = lorenciaSpot.Quantity;
        lorenciaSpot.Quantity--;
        try
        {
            for (var run = 0; run < 2; run++)
            {
                await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
                Assert.That(installed.Version, Is.EqualTo(4));
                Assert.That(lorenciaSpot.Quantity, Is.EqualTo(originalQuantity - 1));
                Assert.That(arena.MonsterSpawns.Where(ClassicFarmSpots.IsFarmSpot).Select(s => s.GetId()), Is.EquivalentTo(arenaSpotIds));
                Assert.That(this._gameConfiguration.Maps.Sum(m => m.MonsterSpawns.Count), Is.EqualTo(count + arenaSpots.Count));
            }
        }
        finally
        {
            lorenciaSpot.Quantity = originalQuantity;
        }
    }

    private void AssertCastleSiegePlugInsAndSuppliersAreActive()
    {
        var typeIds = ClassicPlugInDefaults.GetCastleSiegePlugInTypes().Select(t => t.GUID).ToHashSet();
        Assert.That(typeIds, Does.Contain(typeof(MUnique.OpenMU.GameLogic.CastleSiege.CastleSiegePlugIn).GUID));
        Assert.That(typeIds, Does.Contain(typeof(MUnique.OpenMU.GameLogic.CastleSiege.CastleSiegeRegistrationGuardsmanTalkPlugIn).GUID));
        Assert.That(typeIds, Does.Contain(new Guid("2438FBA6-4962-4BC7-8784-69F89AB53D8F")), "CastleSiegeGroupHandlerPlugIn");
        Assert.That(typeIds, Does.Contain(new Guid("3E5E1A6A-A064-4F3E-8E96-B52860931601")), "CastleSiegeStatusHandlerPlugIn");
        var inactive = this._gameConfiguration.PlugInConfigurations.Where(c => typeIds.Contains(c.TypeId) && !c.IsActive).Select(c => c.TypeId).ToList();
        Assert.That(inactive, Is.Empty);
        var suppliers = this._gameConfiguration.Monsters.Where(m => ClassicCastleSiege.SupplierNumbers.Contains(m.Number)).ToList();
        Assert.That(suppliers, Has.Count.EqualTo(2));
        Assert.That(suppliers.All(m => m.IsActive), Is.True);
    }

    private void AssertCastleSiegeRewardsAndSignOfLordDrop()
    {
        var castleSiege = this._gameConfiguration.CastleSiegeConfiguration!;
        var dropGroups = this._gameConfiguration.DropItemGroups.Where(g => g.GetId() == ClassicCastleSiege.GetSignOfLordDropId()).ToList();
        var lostTower = this._gameConfiguration.Maps.Single(m => m.Number == 4);
        Assert.Multiple(() =>
        {
            Assert.That(castleSiege.RewardItemDefinition, Is.Not.Null);
            Assert.That((castleSiege.RewardItemDefinition!.Group, castleSiege.RewardItemDefinition.Number), Is.EqualTo(((byte)14, (short)11)), "Box of Luck");
            Assert.That(castleSiege.RewardItemLevel, Is.EqualTo(ClassicBoxes.BoxOfKundunPlus4Level));
            Assert.That(castleSiege.RewardItemCount, Is.EqualTo(5));
            Assert.That(castleSiege.ParticipantRewardMinSeconds, Is.EqualTo(ClassicCastleSiege.ParticipantRewardMinSeconds));
            Assert.That(dropGroups, Has.Count.EqualTo(1));
            Assert.That(dropGroups[0].ItemLevel, Is.EqualTo(castleSiege.SignOfLordItemLevel));
            Assert.That(dropGroups[0].PossibleItems.Single(), Is.SameAs(castleSiege.SignOfLordItemDefinition));
            Assert.That(lostTower.DropItemGroups.Count(g => g == dropGroups[0]), Is.EqualTo(1));
        });
    }

    private void AssertSignOfLordStacks()
    {
        var castleSiege = this._gameConfiguration.CastleSiegeConfiguration!;
        var definition = castleSiege.SignOfLordItemDefinition!;
        Item Create(byte level, double pieces) => new() { Definition = definition, Level = level, Durability = pieces };
        Assert.Multiple(() =>
        {
            Assert.That(definition.Durability, Is.EqualTo(ClassicCastleSiege.SignOfLordStackSize));
            Assert.That(Create(castleSiege.SignOfLordItemLevel, 254).CanCompletelyStackOn(Create(castleSiege.SignOfLordItemLevel, 1)), Is.True);
            Assert.That(Create(castleSiege.SignOfLordItemLevel, 255).CanCompletelyStackOn(Create(castleSiege.SignOfLordItemLevel, 1)), Is.False);
            Assert.That(Create(castleSiege.SignOfLordItemLevel, 1).CanCompletelyStackOn(Create(0, 1)), Is.False);
        });
    }

    private void AssertCastleSiegeGameServer()
    {
        var plugInConfigurations = this._gameConfiguration.PlugInConfigurations.Where(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.CastleSiege.CastleSiegePlugIn).GUID).ToList();
        Assert.That(plugInConfigurations, Has.Count.EqualTo(1));
        var configuration = plugInConfigurations[0].GetConfiguration<MUnique.OpenMU.GameLogic.CastleSiege.CastleSiegePlugInConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(plugInConfigurations[0].IsActive, Is.True);
        Assert.That(configuration?.GameServerIds, Is.EqualTo(new byte[] { ClassicPlugInDefaults.CastleSiegeGameServerId }));
    }

    private static MUnique.OpenMU.AttributeSystem.AttributeRelationship GetRelationship(CharacterClass characterClass, MUnique.OpenMU.AttributeSystem.AttributeDefinition target, MUnique.OpenMU.AttributeSystem.AttributeDefinition input)
    {
        return characterClass.AttributeCombinations.Single(r => r.TargetAttribute == target && r.InputAttribute == input);
    }

    private IEnumerable<CharacterClass> GetClasses(params byte[] numbers)
    {
        var classes = this._gameConfiguration.CharacterClasses.Where(c => numbers.Contains(c.Number)).ToList();
        Assert.That(classes, Has.Count.EqualTo(numbers.Length));
        return classes;
    }

    private void SetBaseValue(CharacterClass characterClass, MUnique.OpenMU.AttributeSystem.AttributeDefinition attribute, float value)
    {
        var old = characterClass.BaseAttributeValues.Single(v => v.Definition == attribute);
        characterClass.BaseAttributeValues.Remove(old);
        characterClass.BaseAttributeValues.Add(this._context.CreateNew<MUnique.OpenMU.AttributeSystem.ConstValueAttribute>(value, old.Definition!, old.AggregateType));
    }

    private List<MUnique.OpenMU.DataModel.Attributes.PowerUpDefinition> GetSwellLifeHealthIncreases()
    {
        var powerUps = this._gameConfiguration.MagicEffects
            .SelectMany(e => e.PowerUpDefinitions)
            .Where(p => p.TargetAttribute == Stats.SwellLifeHealthIncrease && p.Boost is not null)
            .ToList();
        Assert.That(powerUps, Is.Not.Empty);
        return powerUps;
    }

    private void AssertClassBalance()
    {
        Assert.That(this._gameConfiguration.Attributes.Single(a => a == Stats.SoulBarrierReceiveDecrement).MaximumValue, Is.EqualTo(0.5f));
        Assert.That(this._gameConfiguration.Attributes.Single(a => a == Stats.SkillMultiplier).MaximumValue, Is.EqualTo(3.8f));
        Assert.That(this.GetSwellLifeHealthIncreases().Select(p => p.Boost!.MaximumValue), Is.All.EqualTo(1f));
        foreach (var characterClass in this.GetClasses(0, 2, 3))
        {
            Assert.That(GetRelationship(characterClass, Stats.MagicSpeed, Stats.TotalAgility).InputOperand, Is.EqualTo(0.2f), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(characterClass.BaseAttributeValues.Any(v => v.Definition == Stats.PointsPerReset), Is.False, "wizards keep the default points per reset");
        }

        foreach (var characterClass in this.GetClasses(12, 13))
        {
            Assert.That(characterClass.BaseAttributeValues.Single(v => v.Definition == Stats.WizardryBaseDmgIncrease).Value, Is.EqualTo(0.75f), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(characterClass.BaseAttributeValues.Single(v => v.Definition == Stats.PointsPerReset).Value, Is.EqualTo(600), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.MagicSpeed, Stats.TotalAgility).InputOperand, Is.EqualTo(0.1f), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.MinimumPhysBaseDmg, Stats.TotalStrength).InputOperand, Is.EqualTo(1f / 4), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.MaximumPhysBaseDmg, Stats.TotalStrength).InputOperand, Is.EqualTo(3f / 8), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.DefenseBase, Stats.TotalStrength).InputOperand, Is.EqualTo(0.06f), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.SkillMultiplier, Stats.TotalStrength).InputOperand, Is.EqualTo(0.00003f), characterClass.Name.ValueInNeutralLanguage);
        }

        foreach (var characterClass in this.GetClasses(8, 10, 11))
        {
            Assert.That(characterClass.BaseAttributeValues.Single(v => v.Definition == Stats.AttackDamageIncrease).Value, Is.EqualTo(1.2f), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.AttackRatePvp, Stats.TotalAgility).InputOperand, Is.EqualTo(1.0f), characterClass.Name.ValueInNeutralLanguage);
        }

        foreach (var characterClass in this.GetClasses(4, 6, 7))
        {
            Assert.That(characterClass.BaseAttributeValues.Single(v => v.Definition == Stats.SkillMultiplier).Value, Is.EqualTo(2f), characterClass.Name.ValueInNeutralLanguage);
            Assert.That(GetRelationship(characterClass, Stats.SkillMultiplier, Stats.TotalEnergy).InputOperand, Is.EqualTo(0.0018f), characterClass.Name.ValueInNeutralLanguage);
        }
    }

    private void AssertArenaWarpLevel()
    {
        var arenaWarps = this._gameConfiguration.WarpList.Where(w => w.Gate?.Map?.Number == 6).ToList();
        Assert.That(arenaWarps, Is.Not.Empty);
        Assert.That(arenaWarps.Select(w => w.LevelRequirement), Is.All.EqualTo(ClassicArenaWarp.LevelRequirement));
        Assert.That(ClassicArenaWarp.LevelRequirement, Is.EqualTo(250));
    }

    private void AssertPvpClassBalance()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).GUID);
        Assert.That(plugInConfiguration.IsActive, Is.True);
        var configuration = plugInConfiguration.GetConfiguration<MUnique.OpenMU.GameLogic.PvP.PvpClassBalanceConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        var expected = ClassicPvpClassBalance.CreateConfiguration();
        Assert.That(configuration.LevelsPerReset, Is.EqualTo(expected.LevelsPerReset));
        Assert.That(configuration.PotionVitalityShare, Is.EqualTo(0.09f));
        Assert.That(configuration.PotionLimitDuration, Is.EqualTo(TimeSpan.FromSeconds(10)));
        Assert.That(configuration.VanishedDamageFactor, Is.EqualTo(0.15f), "attacks while a teleport hides the attacker");
        Assert.That(configuration.ComboBonusFactor, Is.EqualTo(0.5f), "the combo bonus of the Knight");
        Assert.That(configuration.VitalityDamages.Select(v => (v.CharacterClass, v.Exponent)), Is.EqualTo(new[] { ((byte)4, 0.4f) }), "the Knight with a lot of vitality");
        Assert.That(
            configuration.RepeatedHits.Select(r => (r.SkillNumber, r.CharacterClass, string.Join(";", r.Factors))),
            Is.EqualTo(new[]
            {
                ((short)Skills.SkillNumber.MultiShot, (byte?)null, string.Join(";", ClassicPvpClassBalance.MultiShotRepeatedHitFactors)),
                ((short)Skills.SkillNumber.EvilSpirit, (byte?)0, string.Join(";", ClassicPvpClassBalance.EvilSpiritRepeatedHitFactors)),
            }));
        Assert.That(configuration.WeaponFactorExponent, Is.EqualTo(0.3f));
        Assert.That((configuration.WeaponFactorStartStage, configuration.WeaponFactorFullStage), Is.EqualTo((1100, 1900)));
        Assert.That(
            configuration.WeaponReferences.Select(r => (r.CharacterClass, r.PhysicalDamage, r.WizardryDamage)),
            Is.EquivalentTo(new[] { ((byte)0, 0f, 217f), ((byte)4, 184f, 0f), ((byte)8, 262f, 0f), ((byte)12, 202.5f, 217f) }));
        Assert.That(
            configuration.Matchups.Where(p => p is { CharacterClass: 8, DefenderClass: 4 }).OrderBy(p => p.Stage).Select(p => p.PhysicalDamageFactor),
            Is.EqualTo(new[] { 1f, 0.864f, 0.864f, 0.857f, 0.791f, 0.784f, 0.699f, 0.774f }).Within(0.0012f),
            "the Elf against the Knight, calibrated with the reduced Multi-Shot arrows and the timing of the client");
        Assert.That(configuration.Points.Select(p => (p.CharacterClass, p.Stage, p.PhysicalDamageFactor, p.WizardryDamageFactor)), Is.EquivalentTo(expected.Points.Select(p => (p.CharacterClass, p.Stage, p.PhysicalDamageFactor, p.WizardryDamageFactor))));
        Assert.That(configuration.Points.Select(p => p.CharacterClass).Distinct(), Is.EquivalentTo(new byte[] { 0, 4, 8, 12 }));
        Assert.That(configuration.Matchups, Is.Not.Empty);
        Assert.That(
            configuration.Matchups.Select(p => (p.CharacterClass, p.DefenderClass, p.Stage, p.PhysicalDamageFactor, p.WizardryDamageFactor)),
            Is.EquivalentTo(expected.Matchups.Select(p => (p.CharacterClass, p.DefenderClass, p.Stage, p.PhysicalDamageFactor, p.WizardryDamageFactor))));
        Assert.That(configuration.EquipmentProfiles, Has.Count.EqualTo(45));
        Assert.That(configuration.EquipmentProfiles.Count(p => p.EquipmentGroup == 1), Is.EqualTo(25), "the exchange sets from +9 to +13");
        Assert.That(configuration.EquipmentProfiles.Count(p => p.EquipmentGroup == 0 && p.ItemLevel >= 11), Is.EqualTo(15), "the Kundun +5 sets from +11 to +13");
        Assert.That(
            configuration.EquipmentProfiles.Select(p => (p.CharacterClass, p.ItemLevel, p.EquipmentGroup, p.ArmorNumber, p.RequiresHelmet, p.WeaponGroup, p.WeaponNumber, p.RequiresDualWield)),
            Is.EquivalentTo(expected.EquipmentProfiles.Select(p => (p.CharacterClass, p.ItemLevel, p.EquipmentGroup, p.ArmorNumber, p.RequiresHelmet, p.WeaponGroup, p.WeaponNumber, p.RequiresDualWield))));
        Assert.That(configuration.EquipmentMatchups.Count(p => p.ItemLevel == 10 && p.EquipmentGroup == 0), Is.EqualTo(13 * 8), "the Kundun +4 sets, with the low reset matchups");
        Assert.That(
            configuration.EquipmentMatchups.GroupBy(p => (p.ItemLevel, p.EquipmentGroup, p.CharacterClass, p.DefenderClass, p.Stage)).Where(g => g.Count() > 1).Select(g => g.Key),
            Is.Empty,
            "one point per matchup line and stage");
        Assert.That(configuration.EquipmentMatchups.Count(p => p.ItemLevel >= 10 && p.EquipmentGroup == 1), Is.EqualTo(4 * 128), "every class line against every class line at 8 stages");
        Assert.That(configuration.EquipmentMatchups.Count(p => p.ItemLevel >= 12 && p.EquipmentGroup == 0), Is.EqualTo(2 * 128), "the upgraded Kundun +5 sets");
        Assert.That(
            configuration.EquipmentMatchups.Select(p => (p.ItemLevel, p.EquipmentGroup, p.CharacterClass, p.DefenderClass, p.Stage, p.PhysicalDamageFactor, p.WizardryDamageFactor)),
            Is.EquivalentTo(expected.EquipmentMatchups.Select(p => (p.ItemLevel, p.EquipmentGroup, p.CharacterClass, p.DefenderClass, p.Stage, p.PhysicalDamageFactor, p.WizardryDamageFactor))));
    }

    private MUnique.OpenMU.GameLogic.Resets.StatResetConfiguration AssertStatResetRequirements()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.Resets.StatResetFeaturePlugIn).GUID);
        Assert.That(plugInConfiguration.IsActive, Is.True);
        var configuration = plugInConfiguration.GetConfiguration<MUnique.OpenMU.GameLogic.Resets.StatResetConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(configuration?.RequiredLevel, Is.EqualTo(50));
        Assert.That(configuration?.RequiredMoney, Is.EqualTo(1_000_000_000));
        return configuration!;
    }

    private void AssertPkClearCost()
    {
        var plugInConfigurations = this._gameConfiguration.PlugInConfigurations.Where(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.PkClearChatCommandPlugIn).GUID).ToList();
        Assert.That(plugInConfigurations, Has.Count.EqualTo(1));
        var configuration = plugInConfigurations[0].GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.PkClearChatCommandPlugIn.PKClearConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        Assert.That(plugInConfigurations[0].IsActive, Is.True);
        Assert.That(configuration?.AllowRegularPlayers, Is.True);
        Assert.That(configuration?.ZenCostPerKill, Is.EqualTo(2_000_000_000));
        Assert.That(configuration?.MaximumZenCost, Is.EqualTo(2_000_000_000));
    }

    private void AssertDuelsEnabled()
    {
        var duelConfiguration = this._gameConfiguration.DuelConfiguration;
        Assert.Multiple(() =>
        {
            Assert.That(this._gameConfiguration.Maps.Single(m => m.Number == 64).IsActive, Is.True, "Duel Arena");
            Assert.That(this._gameConfiguration.Maps.Single(m => m.Number == 63).IsActive, Is.False, "Vulcanus");
            Assert.That(duelConfiguration?.DuelAreas, Has.Count.EqualTo(4));
            Assert.That(duelConfiguration?.DuelAreas.Select(a => a.FirstPlayerGate?.Map?.Number), Is.All.EqualTo((short)64));
            Assert.That(duelConfiguration?.Exit?.Map?.Number, Is.EqualTo((short)0), "Lorencia");
            Assert.That(duelConfiguration?.Exit?.IsSpawnGate, Is.True);
        });
    }

    private void AssertClassicWingCraftings()
    {
        var craftings = this._gameConfiguration.Monsters.Single(m => m.NpcWindow == NpcWindow.ChaosMachine).ItemCraftings;
        IEnumerable<(byte, short)> GetResults(byte number) => craftings.Single(c => c.Number == number).SimpleCraftingSettings!.ResultItems
            .Select(r => (r.ItemDefinition!.Group, r.ItemDefinition.Number));

        Assert.That(GetResults(11), Is.EquivalentTo(new (byte, short)[] { (12, 0), (12, 1), (12, 2) }), "1st Level Wings: Elf, Heaven, Satan");
        Assert.That(GetResults(7), Is.EquivalentTo(new (byte, short)[] { (12, 3), (12, 4), (12, 5), (12, 6) }), "2nd Level Wings: Spirits, Soul, Dragon, Darkness");
        Assert.That(craftings.Where(c => c.Number is 24 or 38 or 39), Is.Empty, "no capes and third wings");
        var wingResults = craftings
            .SelectMany(c => c.SimpleCraftingSettings?.ResultItems ?? Enumerable.Empty<ItemCraftingResultItem>())
            .Select(r => r.ItemDefinition)
            .OfType<ItemDefinition>()
            .Where(i => i.ItemSlot?.ItemSlots.Contains(InventoryConstants.WingsSlot) is true);
        Assert.That(wingResults.Select(i => (i.Group, i.Number)), Is.SubsetOf(ClassicWingCraftings.CraftableWings), "no other wings are created");
    }

    private void AssertJewelOfGuardianDrop()
    {
        var dropGroups = this._gameConfiguration.DropItemGroups.Where(g => g.GetId() == ClassicCastleSiege.GetJewelOfGuardianDropId()).ToList();
        var lostTower = this._gameConfiguration.Maps.Single(m => m.Number == 4);
        Assert.That(dropGroups, Has.Count.EqualTo(1));
        var jewel = dropGroups[0].PossibleItems.Single();
        Assert.Multiple(() =>
        {
            Assert.That((jewel.Group, jewel.Number), Is.EqualTo(((byte)14, (short)31)), "Jewel of Guardian");
            Assert.That(dropGroups[0].Chance, Is.EqualTo(ClassicCastleSiege.JewelOfGuardianDropChance));
            Assert.That(dropGroups[0].MinimumMonsterLevel, Is.EqualTo(ClassicCastleSiege.JewelOfGuardianMinimumMonsterLevel));
            Assert.That(lostTower.DropItemGroups.Count(g => g == dropGroups[0]), Is.EqualTo(1));
        });
    }

    private void AssertJewelOfChaosDrop()
    {
        var jewelOfChaos = this._gameConfiguration.Items.Single(i => i.Group == 12 && i.Number == 15);
        Assert.That(jewelOfChaos.DropLevel, Is.EqualTo(12));
        Assert.That(jewelOfChaos.MaximumDropLevel, Is.Null);

        var highMaps = this._gameConfiguration.Maps.Where(m => m.Number is 7 or 8 or 10 or 33 or 37).ToList();
        Assert.That(highMaps, Has.Count.EqualTo(5));
        Assert.That(highMaps, Has.All.Matches<GameMapDefinition>(m => m.DropItemGroups.Any(g => g.ItemType == SpecialItemType.Jewel && g.PossibleItems.Contains(jewelOfChaos))));
    }

    private void AssertJewelryDrops()
    {
        var jewelry = this._gameConfiguration.Items.Where(i => ClassicJewelryDrops.Jewelry.Contains((i.Group, i.Number))).ToList();
        Assert.That(jewelry, Has.Count.EqualTo(12));
        Assert.That(jewelry, Has.All.Matches<ItemDefinition>(i => i.IsActive && !i.DropsFromMonsters));

        var normal = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicJewelryDrops.GetNormalDropGroupId());
        Assert.That(normal.ItemType, Is.EqualTo(SpecialItemType.None));
        Assert.That(normal.Chance, Is.EqualTo(ClassicJewelryDrops.JewelryDropChance));
        Assert.That(normal.MinimumMonsterLevel, Is.Null);
        Assert.That(normal.PossibleItems, Is.EquivalentTo(jewelry));

        var excellent = this._gameConfiguration.DropItemGroups.Single(g => g.GetId() == ClassicJewelryDrops.GetExcellentDropGroupId());
        Assert.That(excellent.ItemType, Is.EqualTo(SpecialItemType.Excellent));
        Assert.That(excellent.Chance, Is.EqualTo(ClassicJewelryDrops.ExcellentJewelryDropChance));
        Assert.That(excellent.MinimumMonsterLevel, Is.EqualTo(50));
        Assert.That(excellent.PossibleItems, Is.EquivalentTo(jewelry));

        var mapsWithJewels = this._gameConfiguration.Maps.Where(m => m.DropItemGroups.Any(g => g.ItemType == SpecialItemType.Jewel)).ToList();
        Assert.That(mapsWithJewels, Is.Not.Empty);
        Assert.That(mapsWithJewels, Has.All.Matches<GameMapDefinition>(m => m.DropItemGroups.Contains(normal) && m.DropItemGroups.Contains(excellent)));
    }

    private static void AssertArenaPensCanBeEntered(GameMapDefinition arena)
    {
        // A tile in the middle of each pen.
        var pens = new (int X, int Y)[] { (10, 38), (29, 38), (47, 39), (10, 56), (29, 56), (47, 57), (47, 83), (10, 74), (29, 74), (10, 92), (29, 92) };
        var terrain = new GameMapTerrain(arena);
        var reached = GetReachableTiles(terrain, (102, 116)); // The arrival gate of the Arena.

        Assert.That(pens, Has.All.Matches<(int X, int Y)>(reached.Contains));
    }

    private List<ItemDefinition> GetArchangelWeapons()
        => this._gameConfiguration.Items.Where(i => ClassicBoxes.ArchangelWeapons.Contains((i.Group, i.Number))).ToList();

    private async Task SetBoxUpdateVersionAsync(ClassicBoxesUpdatePlugIn update, int version)
    {
        var updates = await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false);
        var entry = updates.FirstOrDefault(u => u.Key == update.Key) ?? this._context.CreateNew<ConfigurationUpdate>();
        entry.Key = update.Key;
        entry.Version = version;
    }

    private void AssertIcarusMonstersHaveOriginalStrength()
    {
        foreach (var (number, health, minimumDamage, maximumDamage, defense, attackRate, defenseRate) in new[]
        {
            (72, 41_000, 560, 610, 425, 690, 270),
            (73, 29_000, 425, 480, 305, 570, 210),
            (74, 34_500, 489, 540, 360, 620, 240),
            (75, 50_000, 650, 700, 495, 800, 305),
        })
        {
            var monster = this._gameConfiguration.Monsters.Single(m => m.Number == number);
            float GetValue(AttributeSystem.AttributeDefinition attribute)
                => monster.Attributes.Single(a => a.AttributeDefinition == attribute.GetPersistent(this._gameConfiguration)).Value;

            Assert.That(GetValue(Stats.MaximumHealth), Is.EqualTo(health), $"Health of {number}");
            Assert.That(GetValue(Stats.MinimumPhysBaseDmg), Is.EqualTo(minimumDamage), $"Minimum damage of {number}");
            Assert.That(GetValue(Stats.MaximumPhysBaseDmg), Is.EqualTo(maximumDamage), $"Maximum damage of {number}");
            Assert.That(GetValue(Stats.DefenseBase), Is.EqualTo(defense), $"Defense of {number}");
            Assert.That(GetValue(Stats.AttackRatePvm), Is.EqualTo(attackRate), $"Attack rate of {number}");
            Assert.That(GetValue(Stats.DefenseRatePvm), Is.EqualTo(defenseRate), $"Defense rate of {number}");
        }
    }

    private void AssertDarkLordLeftoversAreRemoved()
    {
        static bool DropsDarkLordItem(DropItemGroup group)
            => group.GetId() == ClassicDarkLordLeftovers.CrestOfMonarchDropGroupId
               || group.PossibleItems.Any(i => i is { Group: 13, Number: 31 });

        Assert.That(this._gameConfiguration.Items.Single(i => i is { Group: 13, Number: 31 }).IsActive, Is.False);
        Assert.That(this._gameConfiguration.Monsters.Single(m => m.Number == 226).IsActive, Is.False);
        Assert.That(this._gameConfiguration.DropItemGroups.Where(DropsDarkLordItem), Is.Empty);
        Assert.That(this._gameConfiguration.Maps.SelectMany(m => m.DropItemGroups).Where(DropsDarkLordItem), Is.Empty);
        Assert.That(this._gameConfiguration.Monsters.SelectMany(m => m.DropItemGroups).Where(DropsDarkLordItem), Is.Empty);
        Assert.That(
            this._gameConfiguration.Maps.Single(m => m.Number == 10 && m.Discriminator == 0).DropItemGroups.SelectMany(g => g.PossibleItems).Any(i => i is { Group: 13, Number: 14 }),
            Is.True,
            "The Loch's Feather still drops in Icarus.");
    }

    private void AssertMagicGladiatorSkillsAreSold()
    {
        var definitions = this._gameConfiguration.Items.Where(ClassicMagicGladiatorSkills.IsMagicGladiatorSkillItem).ToList();
        Assert.That(definitions.Select(d => (d.Group, d.Number)), Is.EquivalentTo(new (byte, short)[] { (12, 47), (15, 29) }));
        foreach (var definition in definitions)
        {
            Assert.That(definition.IsActive, Is.True, $"{definition.Group}/{definition.Number} is active");
            Assert.That(definition.Requirements.Any(r => r.Attribute?.Id == Stats.Level.Id), Is.False, $"{definition.Group}/{definition.Number} has no level requirement");
            foreach (var merchant in new short[] { 254, 251, 242 })
            {
                var store = this._gameConfiguration.Monsters.Single(m => m.Number == merchant).MerchantStore!;
                Assert.That(store.Items.Count(i => i.Definition == definition), Is.EqualTo(merchant == 251 ? 1 : 0), $"{definition.Group}/{definition.Number} at {merchant}");
            }
        }
    }

    private void AssertMultiShotIsSold()
    {
        var definition = this._gameConfiguration.Items.Single(ClassicElfSkills.IsElfSkillItem);
        Assert.That((definition.Group, definition.Number), Is.EqualTo(((byte)12, (short)45)));
        Assert.That(definition.IsActive, Is.True);
        Assert.That(definition.Skill?.Number, Is.EqualTo((short)Skills.SkillNumber.MultiShot));
        Assert.That(definition.Requirements.Any(r => r.Attribute?.Id == Stats.Level.Id), Is.False, "no level requirement");
        Assert.That(definition.QualifiedCharacters.Select(c => c.Number), Does.Contain((byte)CharacterClasses.CharacterClassNumber.MuseElf));
        foreach (var merchant in new short[] { 254, 251, 242 })
        {
            var store = this._gameConfiguration.Monsters.Single(m => m.Number == merchant).MerchantStore!;
            Assert.That(store.Items.Count(i => i.Definition == definition), Is.EqualTo(merchant == 242 ? 1 : 0), $"at {merchant}");
        }
    }

    private void AssertSecondClassSkillsAreSold()
    {
        ItemStorage StoreOf(short merchantNumber) => this._gameConfiguration.Monsters.Single(m => m.Number == merchantNumber).MerchantStore!;
        var expected = new (short Merchant, byte Group, short Number)[]
        {
            (254, 15, 16), // Scroll of Decay
            (254, 15, 17), // Scroll of Ice Storm
            (254, 15, 18), // Scroll of Nova
            (251, 12, 12), // Orb of Rageful Blow
            (251, 12, 19), // Orb of Death Stab
            (251, 12, 16), // Orb of Fire Slash
            (242, 12, 18), // Orb of Ice Arrow
        };

        foreach (var (merchant, group, number) in expected)
        {
            var definition = this._gameConfiguration.Items.Single(i => i.Group == group && i.Number == number);
            Assert.That(definition.IsActive, Is.True, $"{group}/{number} is active");
            foreach (var other in new short[] { 254, 251, 242 })
            {
                Assert.That(StoreOf(other).Items.Count(i => i.Definition == definition), Is.EqualTo(other == merchant ? 1 : 0), $"{group}/{number} at {other}");
            }
        }
    }

    /// <summary>
    /// Tests that the classic data has the speed limits per class: the limit of the speed definitions is the highest
    /// limit of the classes with their reset bonus, the Ale adds 10, and the plugin is active with the limits of all classic classes.
    /// The update restores them on an existing database, also when it's applied twice.
    /// </summary>
    [Test]
    public async Task SpeedLimitsPerClassAreActiveAsync()
    {
        var ale = this._gameConfiguration.MagicEffects
            .Single(effect => effect.Number == 201)
            .PowerUpDefinitions.Single(powerUp => powerUp.TargetAttribute == Stats.AttackSpeedAny);
        var attackSpeed = this._gameConfiguration.Attributes.Single(attribute => attribute == Stats.AttackSpeed);
        var magicSpeed = this._gameConfiguration.Attributes.Single(attribute => attribute == Stats.MagicSpeed);
        var typeId = typeof(SpeedLimitPlugIn).GUID;

        void AssertSpeedLimits(string state)
        {
            var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
            var configuration = plugIn.GetConfiguration<SpeedLimitConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
            Assert.Multiple(() =>
            {
                Assert.That(ale.Boost!.ConstantValue.Value, Is.EqualTo(10), state);
                Assert.That(attackSpeed.MaximumValue, Is.EqualTo(346), state);
                Assert.That(magicSpeed.MaximumValue, Is.EqualTo(346), state);
                Assert.That(plugIn.IsActive, Is.True, state);
                Assert.That(configuration?.PreviousLimit, Is.EqualTo(200), state);
                Assert.That(configuration?.OpeningStartResets, Is.EqualTo(10), state);
                Assert.That(configuration?.OpeningEndResets, Is.EqualTo(15), state);
                Assert.That(configuration?.Entries.Select(entry => entry.FullAgilitySpeed), Is.All.EqualTo(200), state);
                Assert.That(configuration?.Entries.Select(entry => entry.AgilitySpeedMaximum), Is.All.EqualTo(200), state);
                Assert.That(configuration?.Entries.Select(entry => (entry.CharacterClass, entry.Speed)), Is.Unique, state);
                Assert.That(
                    configuration?.Entries.Select(entry => entry.CharacterClass).Distinct(),
                    Is.SupersetOf(this._gameConfiguration.CharacterClasses.Where(c => c.IsActive).Select(c => c.Number)),
                    state);
                Assert.That(configuration?.Entries, Has.Count.EqualTo(2 * 11), state);
                Assert.That(configuration?.Entries.Max(entry => entry.Maximum), Is.EqualTo(320), state);
                Assert.That(configuration?.Entries.Max(entry => entry.Maximum + entry.ResetBonus), Is.EqualTo(346), state);
                Assert.That(configuration?.ResetBonusStartResets, Is.EqualTo(15), state);
                Assert.That(configuration?.ResetBonusEndResets, Is.EqualTo(55), state);
            });
        }

        AssertSpeedLimits("fresh data");

        ale.Boost!.ConstantValue.Value = 20;
        attackSpeed.MaximumValue = 200;
        magicSpeed.MaximumValue = 200;
        this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).IsActive = false;
        var update = new ClassicSpeedLimitUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertSpeedLimits("updated data");
    }

    /// <summary>
    /// Tests that the speed of the items always counts, for every class with a speed limit and at every reset count: with an agility speed
    /// at its limit, the fastest gear which the class can wear adds its whole speed and stays below the maximum of the class.
    /// </summary>
    [Test]
    public void SpeedOfTheFastestItemsIsNeverCut()
    {
        var configuration = ClassicSpeedLimit.CreateConfiguration();
        var attributeMaximum = this._gameConfiguration.Attributes.Single(attribute => attribute == Stats.AttackSpeed).MaximumValue;
        float GetSpeed(ItemDefinition item, MUnique.OpenMU.AttributeSystem.AttributeDefinition attribute) => item.BasePowerUpAttributes.Where(p => p.TargetAttribute == attribute).Sum(p => p.BaseValue);
        const float excellentOption = 7;
        const float dinorantOption = 5;

        foreach (var entry in configuration.Entries)
        {
            var wearable = this._gameConfiguration.Items.Where(item => item.QualifiedCharacters.Any(c => c.Number == entry.CharacterClass)).ToList();
            if (wearable.Count == 0)
            {
                continue;
            }

            var weapon = wearable.Max(item => GetSpeed(item, Stats.AttackSpeedByWeapon));
            var gloves = wearable.Max(item => GetSpeed(item, Stats.AttackSpeedAny));
            var options = (3 * excellentOption) + dinorantOption; // two weapons and the pendant
            var effects = ClassicSpeedLimit.AleAttackSpeed;
            var any = weapon + gloves + options + effects;
            foreach (var resets in new[] { 0, 10, 12, 15, 30, 55 })
            {
                var bare = configuration.Calculate(entry, new SpeedParts(1000, 0, 0, 0, 0), resets);
                var geared = configuration.Calculate(entry, new SpeedParts(1000 + any, any, weapon, gloves, effects), resets);
                Assert.Multiple(() =>
                {
                    Assert.That(bare, Is.EqualTo(200 + (entry.ResetBonus * configuration.GetResetBonusShare(resets))).Within(0.01f), $"class {entry.CharacterClass}, {resets} resets");
                    Assert.That(geared - bare, Is.GreaterThanOrEqualTo(any - 0.01f), $"class {entry.CharacterClass}, {resets} resets, items {any}");
                    Assert.That(geared, Is.LessThan(entry.Maximum + entry.ResetBonus).And.LessThan(attributeMaximum), $"class {entry.CharacterClass}, {resets} resets");
                });
            }
        }
    }

    /// <summary>
    /// Tests that the Kalima entry items, the Symbol of Kundun and the Lost Map, don't drop in the classic data,
    /// and that the <see cref="ClassicKalimaEntryDropsUpdatePlugIn"/> removes their drops from existing data.
    /// </summary>
    [Test]
    public async ValueTask KalimaEntryItemsDontDropAsync()
    {
        bool IsKalimaEntryItem(ItemDefinition item) => item is { Group: 14, Number: 28 or 29 };

        Assert.That(this._gameConfiguration.DropItemGroups.Where(g => g.PossibleItems.Any(IsKalimaEntryItem)), Is.Empty, "fresh data");

        var symbolOfKundun = this._gameConfiguration.Items.Single(i => i is { Group: 14, Number: 29 });
        var dropGroup = this._context.CreateNew<DropItemGroup>();
        dropGroup.ItemLevel = 1;
        dropGroup.Chance = 0.003;
        dropGroup.PossibleItems.Add(symbolOfKundun);
        this._gameConfiguration.DropItemGroups.Add(dropGroup);
        var lorencia = this._gameConfiguration.Maps.First(m => m.Number == 0);
        lorencia.DropItemGroups.Add(dropGroup);

        var update = new ClassicKalimaEntryDropsUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        Assert.That(this._gameConfiguration.DropItemGroups.Where(g => g.PossibleItems.Any(IsKalimaEntryItem)), Is.Empty, "updated data");
        Assert.That(lorencia.DropItemGroups, Does.Not.Contain(dropGroup));
        Assert.That(this._gameConfiguration.Items, Does.Contain(symbolOfKundun), "the item itself stays");
    }

    /// <summary>
    /// Tests that the excellent items of the drops and the Boxes of Kundun get three options with 5 %, two with 25 % and luck with 50 %,
    /// in fresh data and by the <see cref="ClassicExcellentOptionRatesUpdatePlugIn"/> in existing data.
    /// </summary>
    [Test]
    public async ValueTask ExcellentOptionRatesAreConfiguredAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.ExcellentOptionRatesPlugIn).GUID;
        void AssertRates(string state)
        {
            var plugIn = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
            var rates = plugIn.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.ExcellentOptionRatesConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
            Assert.That(plugIn.IsActive, Is.True, state);
            Assert.That((rates?.ThreeOptionsChance, rates?.TwoOptionsChance, rates?.LuckChance), Is.EqualTo(((double?)5, (double?)25, (double?)50)), state);
        }

        AssertRates("fresh data");

        // Version 2 had lower rates.
        this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).SetConfiguration(
            new MUnique.OpenMU.GameLogic.PlugIns.ExcellentOptionRatesConfiguration { ThreeOptionsChance = 0.5, TwoOptionsChance = 5 },
            new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        var update = new ClassicExcellentOptionRatesUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertRates("updated data");
    }

    /// <summary>
    /// Tests that Ice and Ice Storm slow players with a lower chance and for a shorter time, see <see cref="ClassicIceSlow"/>,
    /// in fresh data and by the <see cref="ClassicPvpClassBalanceGearUpdatePlugIn"/> in existing data.
    /// Monsters keep the original slow.
    /// </summary>
    [Test]
    public async ValueTask IceSpellsSlowPlayersShorterAsync()
    {
        var effects = this._gameConfiguration.Skills
            .Where(s => s.Number is (short)Skills.SkillNumber.Ice or (short)Skills.SkillNumber.IceStorm)
            .Select(s => s.MagicEffectDef!)
            .Distinct()
            .ToList();

        void AssertSlow(string state)
        {
            foreach (var effect in effects)
            {
                Assert.That(effect.ChancePvp?.ConstantValue.Value, Is.EqualTo(ClassicIceSlow.SlowChancePvp), state);
                Assert.That(effect.DurationPvp?.ConstantValue.Value, Is.EqualTo(ClassicIceSlow.SlowSecondsPvp), state);
                Assert.That(effect.Duration?.ConstantValue.Value, Is.EqualTo(10), state);
                Assert.That(effect.Chance, Is.Null, state);
            }
        }

        Assert.That(effects, Is.Not.Empty);
        AssertSlow("fresh data");

        // Data from before the twelfth version of the balance update has no values for players.
        foreach (var effect in effects)
        {
            effect.ChancePvp = null;
            effect.DurationPvp = null;
        }

        var update = new ClassicPvpClassBalanceGearUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertSlow("updated data");
    }

    /// <summary>
    /// Tests that players are protected from chained hit shocks of players for 5 seconds and from chained pushes for 1.5 seconds,
    /// in fresh data and by the <see cref="ClassicHitShockImmunityUpdatePlugIn"/> in existing data.
    /// </summary>
    [Test]
    public async ValueTask PlayerHitShockImmunityIsConfiguredAsync()
    {
        float?[] GetValues(AttributeSystem.AttributeDefinition attribute) => this._gameConfiguration.GlobalBaseAttributeValues
            .Where(v => v.Definition?.Id == attribute.Id && v.AggregateType == AttributeSystem.AggregateType.AddRaw)
            .Select(v => (float?)v.Value)
            .ToArray();

        void AssertImmunity(string state)
        {
            Assert.That(GetValues(Stats.PlayerHitShockImmunitySeconds), Is.EqualTo(new float?[] { 5f }), state);
            Assert.That(GetValues(Stats.PlayerKnockbackImmunitySeconds), Is.EqualTo(new float?[] { 1.5f }), state);
            Assert.That(GetValues(Stats.HitShockChance), Is.EqualTo(new float?[] { 0.25f }), state);
        }

        AssertImmunity("fresh data");

        // Data from before the update has neither the values nor the attributes.
        foreach (var attribute in new[] { Stats.PlayerHitShockImmunitySeconds, Stats.PlayerKnockbackImmunitySeconds })
        {
            this._gameConfiguration.GlobalBaseAttributeValues.Remove(this._gameConfiguration.GlobalBaseAttributeValues.Single(v => v.Definition?.Id == attribute.Id));
            this._gameConfiguration.Attributes.Remove(this._gameConfiguration.Attributes.Single(a => a.Id == attribute.Id));
        }

        var update = new ClassicHitShockImmunityUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertImmunity("updated data");
        Assert.That(this._gameConfiguration.Attributes.Count(a => a.Id == Stats.PlayerHitShockImmunitySeconds.Id), Is.EqualTo(1));
        Assert.That(this._gameConfiguration.Attributes.Count(a => a.Id == Stats.PlayerKnockbackImmunitySeconds.Id), Is.EqualTo(1));

        // Version 4 had 1.5 seconds of hit shock protection and the push protection of today, version 1 no push protection.
        void SetOldHitShockImmunity()
        {
            var hitShock = this._gameConfiguration.GlobalBaseAttributeValues.Single(v => v.Definition?.Id == Stats.PlayerHitShockImmunitySeconds.Id);
            this._gameConfiguration.GlobalBaseAttributeValues.Remove(hitShock);
            this._gameConfiguration.GlobalBaseAttributeValues.Add(this._context.CreateNew<AttributeSystem.ConstValueAttribute>(1.5f, hitShock.Definition!, AttributeSystem.AggregateType.AddRaw));
        }

        SetOldHitShockImmunity();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        AssertImmunity("updated from version 4");

        SetOldHitShockImmunity();
        var knockback = this._gameConfiguration.GlobalBaseAttributeValues.Single(v => v.Definition?.Id == Stats.PlayerKnockbackImmunitySeconds.Id);
        this._gameConfiguration.GlobalBaseAttributeValues.Remove(knockback);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        AssertImmunity("updated from version 1");
    }

    /// <summary>
    /// Tests that one hit of a player deals at most 9,000 damage to the field bosses on their maps, whatever the resets,
    /// and keeps at least a quarter of its damage before the defense,
    /// in fresh data and by the <see cref="ClassicBossResetDamageUpdatePlugIn"/> in existing data.
    /// </summary>
    [Test]
    public async ValueTask BossHitsAreLimitedAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn).GUID;
        void AssertFactors(string state)
        {
            var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
            var configuration = plugInConfiguration.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
            Assert.That(plugInConfiguration.IsActive, Is.True, state);
            Assert.That(configuration?.Bosses.Select(b => (b.MonsterNumber, b.MapNumber)), Is.EquivalentTo(new (short, short?)[] { (49, 7), (38, 4), (59, 8), (63, 8), (77, 10), (309, 6), (309, 33), (80, 7), (82, 8) }), state);
            var plugIn = new MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn { Configuration = configuration };
            Assert.That(configuration!.Steps, Is.Empty, state);
            Assert.That(configuration.MaxDamage, Is.EqualTo(9_000), state);
            Assert.That(configuration.MinimumDamageShare, Is.EqualTo(0.25f), state);
            Assert.That(configuration.FurtherArrowFactor, Is.EqualTo(0.4f), state);
            Assert.That(configuration.MaxPoisonDamage, Is.EqualTo(1_000), state);
            Assert.That(configuration.ClassFactors.Select(c => (c.ClassNumber, c.DamageFactor)), Is.EquivalentTo(new (byte, float)[] { (4, 1.5f), (6, 1.5f), (7, 1.5f) }), state);
            Assert.That(plugIn.GetDamage(23_000, 55), Is.EqualTo(9_000), state);
            Assert.That(plugIn.GetDamage(23_000, 0), Is.EqualTo(9_000), state);
            Assert.That(plugIn.GetDamage(2_400, 55), Is.EqualTo(2_400), state);
            Assert.That(plugIn.GetDamage(300, 1), Is.EqualTo(300), state);
        }

        AssertFactors("fresh data");

        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));
        var update = new ClassicBossResetDamageUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertFactors("updated data");

        var version2 = new MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration();
        version2.Steps.Add(new MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageStep { Resets = 55, DamageFactor = 0.1f });
        this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId).SetConfiguration(version2, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        AssertFactors("updated from version 2");
    }

    /// <summary>
    /// Tests that the wizards, and only they, deal more damage to ordinary monsters, the more with resets, in a new database and after the
    /// <see cref="ClassicMonsterDamageByClassUpdatePlugIn"/>, which changes no other plugin and can be applied again.
    /// </summary>
    [Test]
    public async ValueTask WizardsDealMoreDamageToMonstersAsync()
    {
        var typeId = typeof(MUnique.OpenMU.GameLogic.PlugIns.MonsterDamageByClassPlugIn).GUID;
        void AssertFactors(string state)
        {
            var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId);
            Assert.That(plugInConfiguration.IsActive, Is.True, state);
            var configuration = plugInConfiguration.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.MonsterDamageByClassConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
            foreach (var wizard in new[] { CharacterClasses.CharacterClassNumber.DarkWizard, CharacterClasses.CharacterClassNumber.SoulMaster, CharacterClasses.CharacterClassNumber.GrandMaster })
            {
                Assert.That(configuration.Classes.Where(c => c.ClassNumber == (byte)wizard).Select(c => (c.Resets, c.DamageFactor)), Is.EqualTo(new[] { (1, 1.15f), (5, 1.35f), (10, 1.5f) }), $"{state}, {wizard}");
            }

            Assert.That(configuration.Classes, Has.Count.EqualTo(9), state);
        }

        List<string> DescribeOthers() => this._gameConfiguration.PlugInConfigurations.Where(c => c.TypeId != typeId).Select(c => $"{c.TypeId} {c.IsActive} {c.CustomConfiguration}").ToList();

        AssertFactors("fresh data");

        this._gameConfiguration.PlugInConfigurations.Remove(this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeId));
        var others = DescribeOthers();
        var update = new ClassicMonsterDamageByClassUpdatePlugIn();
        for (var run = 0; run < 2; run++)
        {
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            AssertFactors("updated data");
            Assert.That(DescribeOthers(), Is.EqualTo(others));
        }
    }

    /// <summary>
    /// Tests that the <see cref="ClassicBossResetDamageUpdatePlugIn"/> adds the rules of version 4 to a database with version 3,
    /// but keeps the limit of one hit which the server owner changed in the admin panel.
    /// </summary>
    [Test]
    public async ValueTask BossDamageUpdateKeepsLimitOfOwnerAsync()
    {
        var plugInConfiguration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn).GUID);
        var version3 = new MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration { MaxDamage = 8_000 };
        plugInConfiguration.SetConfiguration(version3, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());

        var update = new ClassicBossResetDamageUpdatePlugIn();
        var updates = await this._context.GetAsync<ConfigurationUpdate>().ConfigureAwait(false);
        var entry = updates.FirstOrDefault(u => u.Key == update.Key) ?? this._context.CreateNew<ConfigurationUpdate>();
        entry.Key = update.Key;
        entry.Version = 3;
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        var configuration = plugInConfiguration.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;

        // The tests share the data, so the limit of the initialization is restored for the other tests.
        ClassicPlugInDefaults.ActivateBossResetDamage(this._gameConfiguration, this._context, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());

        Assert.That(configuration.MaxDamage, Is.EqualTo(8_000));
        Assert.That(configuration.MinimumDamageShare, Is.EqualTo(0.25f));
        Assert.That(configuration.FurtherArrowFactor, Is.EqualTo(0.4f));
        Assert.That(configuration.MaxPoisonDamage, Is.EqualTo(1_000));
        Assert.That(configuration.ClassFactors, Has.Count.EqualTo(3));
        Assert.That(configuration.Bosses, Has.Count.EqualTo(9));
    }

    /// <summary>
    /// Tests that the Golden Lizard King and the Golden Tantallos are as strong as the Death Beam Knight, that 4 of each appear
    /// in the Golden Invasion for 2 hours, and that their remaining number is announced.
    /// </summary>
    [Test]
    public void GoldensWithKundunBoxAreAsStrongAsDeathBeamKnight() => this.AssertGoldenInvasion(ClassicBosses.MaxDamage);

    /// <summary>
    /// Tests that the <see cref="ClassicGoldenInvasionUpdatePlugIn"/> does the same in an existing database with the former golden monsters,
    /// keeps the settings of the server owner, and that applying it again changes nothing.
    /// </summary>
    [Test]
    public async ValueTask UpdateStrengthensGoldensAsync()
    {
        var handler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        foreach (var number in new short[] { 80, 82 })
        {
            foreach (var attribute in this._gameConfiguration.Monsters.Single(m => m.Number == number).Attributes.Where(a => a.AttributeDefinition != Stats.Level))
            {
                attribute.Value = 1;
            }
        }

        var bossRules = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn).GUID);
        var bossConfiguration = ClassicBosses.CreateResetDamageConfiguration();
        bossConfiguration.MaxDamage = 8_000;
        foreach (var golden in bossConfiguration.Bosses.Where(b => b.MonsterNumber is 80 or 82).ToList())
        {
            bossConfiguration.Bosses.Remove(golden);
        }

        bossRules.SetConfiguration(bossConfiguration, handler);

        var invasion = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.GoldenInvasionPlugIn).GUID);
        var invasionConfiguration = (MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.PeriodicInvasionConfiguration)new MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.GoldenInvasionPlugIn().CreateDefaultConfig();
        invasionConfiguration.Timetable = [ClassicEvents.GoldenInvasionTime];
        invasion.SetConfiguration(invasionConfiguration, handler);

        var update = new ClassicGoldenInvasionUpdatePlugIn();
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

        this.AssertGoldenInvasion(8_000);

        // The tests share the data, so the limit of the initialization is restored for the other tests.
        ClassicPlugInDefaults.ActivateBossResetDamage(this._gameConfiguration, this._context, handler);
    }

    /// <summary>
    /// Tests that the Golden Invasion is announced 5 minutes before its start and that a reminder follows every 30 minutes.
    /// </summary>
    [Test]
    public void GoldenInvasionIsAnnouncedAndReminded() => this.AssertGoldenAnnouncements("The golden invasion is on until {endTime}! Dragons: {mapName}. Strongest: Atlans, Tarkan.");

    /// <summary>
    /// Tests that the <see cref="ClassicGoldenAnnouncementUpdatePlugIn"/> does the same in an existing database, that it keeps the other settings
    /// and a start message of the server owner, and that applying it again changes nothing.
    /// </summary>
    /// <param name="startMessage">The start message before the update.</param>
    /// <param name="expected">The start message after the update.</param>
    [TestCase("[{mapName}] Golden invasion!", "The golden invasion is on until {endTime}! Dragons: {mapName}. Strongest: Atlans, Tarkan.")]
    [TestCase("Goldens in {mapName}!", "Goldens in {mapName}!")]
    public async ValueTask UpdateAnnouncesGoldenInvasionAsync(string startMessage, string expected)
    {
        var handler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var invasion = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.GoldenInvasionPlugIn).GUID);
        var original = invasion.CustomConfiguration;
        try
        {
            var former = invasion.GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.PeriodicInvasionConfiguration>(handler)!;
            former.StartMessage = startMessage;
            former.AnnouncementLeadTimes = [];
            former.UpcomingMessage = default;
            former.ReminderInterval = TimeSpan.Zero;
            former.ReminderMessage = default;
            invasion.SetConfiguration(former, handler);

            var update = new ClassicGoldenAnnouncementUpdatePlugIn();
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);
            await update.ApplyUpdateAsync(this._context, this._gameConfiguration).ConfigureAwait(false);

            this.AssertGoldenAnnouncements(expected);
            this.AssertGoldenInvasion(ClassicBosses.MaxDamage);
        }
        finally
        {
            // The tests share the data.
            invasion.CustomConfiguration = original;
        }
    }

    private void AssertGoldenAnnouncements(string startMessage)
    {
        var configuration = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.GoldenInvasionPlugIn).GUID)
            .GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.PeriodicInvasionConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        Assert.That(configuration.StartMessage.Value, Is.EqualTo(startMessage));
        Assert.That(configuration.EndMessage.Value, Is.EqualTo("[{mapName}] Golden invasion has ended."));
        Assert.That(configuration.AnnouncementLeadTimes, Is.EqualTo(new[] { TimeSpan.FromMinutes(5) }));
        Assert.That(configuration.UpcomingMessage.Value, Is.EqualTo("The golden invasion starts in {0} minute(s)! The strongest appear in Atlans and Tarkan."));
        Assert.That(configuration.ReminderInterval, Is.EqualTo(TimeSpan.FromMinutes(30)));
        Assert.That(configuration.ReminderMessage.Value, Is.EqualTo("Golden invasion until {endTime}! Strongest ones left: {remaining}."));
    }

    private void AssertGoldenInvasion(int maxDamage)
    {
        var handler = new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler();
        var knight = this._gameConfiguration.Monsters.Single(m => m.Number == 63);
        foreach (var (number, level) in new (short, float)[] { (80, 83), (82, 90) })
        {
            var golden = this._gameConfiguration.Monsters.Single(m => m.Number == number);
            foreach (var attribute in golden.Attributes.Where(a => a.AttributeDefinition != Stats.Level))
            {
                Assert.That(attribute.Value, Is.EqualTo(knight.Attributes.Single(a => a.AttributeDefinition == attribute.AttributeDefinition).Value), $"{number}: {attribute.AttributeDefinition}");
            }

            Assert.That(golden.Attributes, Has.Count.EqualTo(11));
            Assert.That(golden.Attributes.Single(a => a.AttributeDefinition == Stats.Level).Value, Is.EqualTo(level));
            Assert.That(golden.Attributes.Single(a => a.AttributeDefinition == Stats.MaximumHealth).Value, Is.EqualTo(2_000_000));
            Assert.That(golden.NumberOfMaximumItemDrops, Is.EqualTo(1));
            Assert.That(golden.DropItemGroups.Single(g => g.ItemLevel is not null).ItemLevel, Is.EqualTo(ClassicBoxes.BoxOfKundunPlus4Level));
        }

        var bosses = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.BossResetDamagePlugIn).GUID)
            .GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.BossResetDamageConfiguration>(handler)!;
        Assert.That(bosses.MaxDamage, Is.EqualTo(maxDamage));
        Assert.That(bosses.Bosses.Select(b => (b.MonsterNumber, b.MapNumber)), Is.EquivalentTo(new (short, short?)[] { (49, 7), (38, 4), (59, 8), (63, 8), (77, 10), (309, 6), (309, 33), (80, 7), (82, 8) }));

        var invasion = this._gameConfiguration.PlugInConfigurations.Single(c => c.TypeId == typeof(MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.GoldenInvasionPlugIn).GUID)
            .GetConfiguration<MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents.PeriodicInvasionConfiguration>(handler)!;
        Assert.That(invasion.TaskDuration, Is.EqualTo(TimeSpan.FromHours(2)));
        Assert.That(invasion.Timetable, Is.EqualTo(new[] { new TimeOnly(23, 0) }));
        Assert.That(
            invasion.Mobs.Select(m => (m.MonsterId, m.Count, m.AnnounceRemaining)),
            Is.EquivalentTo(new (ushort, ushort, bool)[] { (43, 20, false), (78, 20, false), (54, 20, false), (53, 10, false), (81, 20, false), (80, 4, true), (83, 20, false), (82, 4, true), (79, 10, false) }));
    }
}

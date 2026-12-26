// <copyright file="OlympiadTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;
using static MUnique.OpenMU.GameLogic.PvP.OlympiadSeason;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Exercises the Olympiad calendar, match limits and weekly handover.
/// </summary>
[TestFixture]
public class OlympiadTest
{
    private readonly DateOnly _monday = new(2026, 12, 7);
    private readonly Entrant _first = new(Guid.NewGuid(), Guid.NewGuid(), "First", 1);
    private readonly Entrant _second = new(Guid.NewGuid(), Guid.NewGuid(), "Second", 1);
    private OlympiadConfiguration _rules = null!;

    /// <summary>Creates isolated server storage.</summary>
    [SetUp]
    public void SetUp()
    {
        this._rules = new OlympiadConfiguration { DirectoryPath = Directory.CreateTempSubdirectory().FullName, MinimumHeroWins = 1 };
    }

    /// <summary>Removes the isolated server storage.</summary>
    [TearDown]
    public void TearDown() => Directory.Delete(this._rules.DirectoryPath, true);

    /// <summary>Checks that the command and the timer operate on the same plugin instance.</summary>
    [Test]
    public void Registration()
    {
        var game = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(OlympiadPlugIn).GUID, IsActive = true }]);
        var command = game.PlugInManager.GetStrategy<IChatCommandPlugIn>("/oly");
        Assert.That(command, Is.TypeOf<OlympiadPlugIn>());
        Assert.That(game.PlugInManager.GetActivePlugInsOf<IPeriodicTaskPlugIn>().OfType<OlympiadPlugIn>().Single(), Is.SameAs(command));
    }

    /// <summary>Checks that an edited configuration reaches a league which already runs, e.g. a changed registration time.</summary>
    [Test]
    public void ConfigurationChangeReachesRunningLeague()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var plugIn = new OlympiadPlugIn { Configuration = this._rules };
        var league = plugIn.GetLeague(game);
        var edited = new OlympiadConfiguration { DirectoryPath = this._rules.DirectoryPath, Opens = TimeSpan.FromHours(1), Closes = TimeSpan.FromHours(2) };

        plugIn.Configuration = edited;

        Assert.That(plugIn.GetLeague(game), Is.SameAs(league));
        Assert.That(league.Rules, Is.SameAs(edited));
    }

    /// <summary>Checks that only a class leader with the minimum victories becomes Hero.</summary>
    [Test]
    public async Task MinimumHeroWinsAsync()
    {
        this._rules.MinimumHeroWins = 5;
        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        for (var day = 0; day < 4; day++)
        {
            await season.RecordAsync(new OlympiadSeason.Match(this._monday.AddDays(day), this._first, this._second, this._first.Id)).ConfigureAwait(false);
        }

        Assert.That(season.Heroes(this._rules), Is.Empty);

        await season.RecordAsync(new OlympiadSeason.Match(this._monday.AddDays(4), this._first, this._second, this._first.Id)).ConfigureAwait(false);
        Assert.That(season.Heroes(this._rules).Single().Player, Is.EqualTo(this._first));
        Assert.That(new OlympiadConfiguration().MinimumHeroWins, Is.EqualTo(5));
    }

    /// <summary>Checks the inclusive start, exclusive close and New Year boundary.</summary>
    [Test]
    public void Calendar()
    {
        Assert.That(this._rules.IsOpen(new DateTime(2026, 12, 13, 20, 0, 0)), Is.True);
        Assert.That(this._rules.IsOpen(new DateTime(2026, 12, 13, 23, 0, 0)), Is.False);
        Assert.That(StartOfWeek(new DateTime(2027, 1, 3, 23, 59, 59)), Is.EqualTo(new DateOnly(2026, 12, 28)));
        Assert.That(StartOfWeek(new DateTime(2027, 1, 4)), Is.EqualTo(new DateOnly(2027, 1, 4)));
    }

    /// <summary>Checks that everybody is told five minutes before, at the opening and every 20 minutes until the end, each time once.</summary>
    [Test]
    public async Task AnnouncementsAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var plugIn = new Mock<IOlympiadAnnouncedPlugIn>();
        game.PlugInManager.RegisterPlugInAtPlugInPoint(plugIn.Object);
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        await game.AddPlayerAsync(player).ConfigureAwait(false);
        var evening = new DateTimeOffset(2026, 12, 7, 0, 0, 0, this._rules.UtcOffset);
        var now = evening.AddHours(19.5);
        var shown = new List<string>();
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Setup(p => p.ShowMessageAsync(It.IsAny<string>(), MessageType.GoldenCenter))
            .Callback((string message, MessageType _) => shown.Add($"{now:HH:mm:ss} {message}"));
        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(() => now.ToUniversalTime());
        var league = new OlympiadLeague(game, this._rules, clock.Object);

        for (; now < evening.AddHours(23.5); now = now.AddSeconds(5))
        {
            await league.TickAsync().ConfigureAwait(false);
        }

        var expected = new List<string>
        {
            "19:55:00 The Olympiad starts in 5 minute(s)! Join with /oly open.",
            "20:00:00 The Olympiad has started! Join with /oly open.",
        };
        expected.AddRange(new[] { "20:20", "20:40", "21:00", "21:20", "21:40", "22:00", "22:20", "22:40" }
            .Select(time => $"{time}:00 The Olympiad is on until 23:00 (server time)! Join with /oly open."));
        Assert.That(shown, Is.EqualTo(expected));
        var opens = new DateTime(2026, 12, 7, 16, 0, 0, DateTimeKind.Utc);
        plugIn.Verify(p => p.OlympiadAnnouncedAsync(game, opens, opens.AddHours(3), false), Times.Exactly(2));
        plugIn.Verify(p => p.OlympiadAnnouncedAsync(game, opens, opens.AddHours(3), true), Times.Exactly(8));

        // A server which starts between two announcements waits for the next one.
        shown.Clear();
        now = evening.AddDays(1).AddHours(20).AddMinutes(10);
        var restarted = new OlympiadLeague(game, this._rules, clock.Object);
        await restarted.TickAsync().ConfigureAwait(false);
        Assert.That(shown, Is.Empty);
        now = now.AddMinutes(10);
        await restarted.TickAsync().ConfigureAwait(false);
        Assert.That(shown, Has.Count.EqualTo(1));
    }

    /// <summary>Checks the switched off announcements, an interval which is too short and an opening at midnight.</summary>
    [Test]
    public void AnnouncementSettings()
    {
        var day = new DateTime(2026, 12, 7);
        this._rules.AnnounceBefore = TimeSpan.Zero;
        this._rules.ReminderInterval = TimeSpan.Zero;
        Assert.That(this._rules.GetAnnouncement(day.AddHours(19.99)), Is.Null);
        Assert.That(this._rules.GetAnnouncement(day.AddHours(22))?.DueAt, Is.EqualTo(day.AddHours(20)));
        Assert.That(this._rules.GetAnnouncement(day.AddHours(23)), Is.Null);

        this._rules.ReminderInterval = TimeSpan.FromSeconds(1);
        Assert.That(this._rules.GetAnnouncement(day.AddHours(20).AddSeconds(59))?.DueAt, Is.EqualTo(day.AddHours(20)));

        this._rules.AnnounceBefore = TimeSpan.FromMinutes(5);
        this._rules.Opens = TimeSpan.Zero;
        Assert.That(this._rules.GetAnnouncement(day.AddMinutes(-5)), Is.EqualTo((day.AddMinutes(-5), day)));
    }

    /// <summary>Checks that a configuration which was saved before the announcements existed gets their defaults.</summary>
    [Test]
    public void SavedConfigurationGetsAnnouncements()
    {
        var saved = new PlugInConfiguration { CustomConfiguration = """{ "$id": "", "HostServerId": 0, "Opens": "19:00:00", "Closes": "23:00:00" }""" };
        var rules = saved.GetConfiguration<OlympiadConfiguration>(null!)!;
        Assert.That(rules.Opens, Is.EqualTo(TimeSpan.FromHours(19)));
        Assert.That(rules.AnnounceBefore, Is.EqualTo(TimeSpan.FromMinutes(5)));
        Assert.That(rules.ReminderInterval, Is.EqualTo(TimeSpan.FromMinutes(20)));
    }

    /// <summary>Checks account limits, draws and independent class titles after reload.</summary>
    [Test]
    public async Task LimitsAndClassesAsync()
    {
        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        var other = new Entrant(Guid.NewGuid(), Guid.NewGuid(), "Other", 2);
        Assert.That(season.CanPair(this._first, this._second with { Account = this._first.Account }, this._monday, this._rules), Is.False);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, this._first, this._second, null)).ConfigureAwait(false);
        Assert.That(season.Heroes(this._rules), Is.Empty);
        Assert.That(season.CanPair(this._second, this._first, this._monday, this._rules), Is.True);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, this._second, this._first, null)).ConfigureAwait(false);
        Assert.That(season.CanPair(this._second, this._first, this._monday, this._rules), Is.False);
        Assert.That(season.CanPair(this._second, this._first, this._monday.AddDays(1), this._rules), Is.True);
        this._rules.DailyLimit = 1;
        Assert.That(season.CanPair(other, this._first, this._monday, this._rules), Is.False);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday.AddDays(1), this._first, this._second, this._first.Id)).ConfigureAwait(false);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday.AddDays(2), other, this._second, other.Id)).ConfigureAwait(false);
        var restored = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await restored.LoadAsync().ConfigureAwait(false);
        Assert.That(restored.Heroes(this._rules).Select(s => s.Player), Is.EquivalentTo(new[] { this._first, other }));
        Assert.That(restored.Ranking(this._rules).Select(s => s.Points), Is.EqualTo(new[] { 110, 110, 80 }));
    }

    /// <summary>Checks confirmation, persistence, continued scoring and the normal Monday rollover.</summary>
    [Test]
    public async Task DeclareCurrentLeadersAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var clock = new Mock<TimeProvider>();
        var now = new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.Zero);
        clock.Setup(c => c.GetUtcNow()).Returns(() => now);
        var league = new OlympiadLeague(game, this._rules, clock.Object);
        var empty = await league.PreviewAsync().ConfigureAwait(false);
        Assert.That(await league.DeclareAsync(empty.Monday, empty.Current, empty.Leaders).ConfigureAwait(false), Is.False);

        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, this._first, this._second, this._first.Id)).ConfigureAwait(false);
        league = new OlympiadLeague(game, this._rules, clock.Object);
        var preview = await league.PreviewAsync().ConfigureAwait(false);
        Assert.That(preview.Current, Is.Empty);
        Assert.That(preview.Leaders.Single().CharacterId, Is.EqualTo(this._first.Id));
        var stale = new[] { preview.Leaders.Single() with { Points = 100 } };
        Assert.That(await league.DeclareAsync(preview.Monday, preview.Current, stale).ConfigureAwait(false), Is.False);
        Assert.That(await league.DeclareAsync(preview.Monday, preview.Current, preview.Leaders).ConfigureAwait(false), Is.True);
        Assert.That(await league.DeclareAsync(preview.Monday, preview.Current, preview.Leaders).ConfigureAwait(false), Is.False);

        league = new OlympiadLeague(game, this._rules, clock.Object);
        var restored = await league.PreviewAsync().ConfigureAwait(false);
        Assert.That(restored.Current, Is.EqualTo(preview.Leaders));
        Assert.That(restored.Leaders, Is.EqualTo(preview.Leaders));
        await season.RecordAsync(new OlympiadSeason.Match(this._monday.AddDays(1), this._first, this._second, this._second.Id)).ConfigureAwait(false);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday.AddDays(2), this._first, this._second, this._second.Id)).ConfigureAwait(false);
        now = now.AddDays(7);
        var next = await league.PreviewAsync().ConfigureAwait(false);
        Assert.That(next.Current.Single().CharacterId, Is.EqualTo(this._second.Id));
        Assert.That(next.Leaders, Is.Empty);
    }

    /// <summary>A Legend has the aura of a Hero, and keeps it without a gap when the title is won and when it ends.</summary>
    [Test]
    public async Task LegendAuraIsHeroAuraAsync()
    {
        var game = GameContextTestHelper.CreateGameContext(
        [
            new PlugInConfiguration { TypeId = typeof(OlympiadPlugIn).GUID, IsActive = true },
            new PlugInConfiguration { TypeId = typeof(LegendPlugIn).GUID, IsActive = true },
        ]);
        var plugIn = (OlympiadPlugIn)game.PlugInManager.GetStrategy<IChatCommandPlugIn>("/oly")!;
        plugIn.Configuration = this._rules;
        var league = plugIn.GetLeague(game);
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        player.Account!.LoginName = nameof(this.LegendAuraIsHeroAuraAsync);
        Mock.Get(player.Account).Setup(a => a.AttributeGrants).Returns([new BasicModel.AccountAttributeGrant { Attribute = LegendPlugIn.Status, Value = 1 }]);
        var candidate = this._first with { Id = player.SelectedCharacter!.Id };
        string? GetAura() => player.MagicEffectList.TryGetEffect(OlympiadPlugIn.HeroAuraNumber, out var aura) ? aura.Definition.Name.ToString() : null;

        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(GetAura(), Is.EqualTo("Legend"));

        Assert.That(await league.SetTitleAsync(candidate, await league.PreviewTitleAsync(1).ConfigureAwait(false), "real", 1).ConfigureAwait(false), Is.True);
        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(GetAura(), Is.EqualTo("Olympiad Hero"));

        Assert.That(await league.SetTitleAsync(candidate, await league.PreviewTitleAsync(1).ConfigureAwait(false), "remove", 0).ConfigureAwait(false), Is.True);
        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(GetAura(), Is.EqualTo("Legend"));
    }

    /// <summary>The message of a Hero is shown to everyone as system message and in the chat window; of others, it isn't sent.</summary>
    [Test]
    public async Task HeroChatAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var hero = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        var reader = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        hero.SelectedCharacter!.Name = "Winner";
        reader.SelectedCharacter!.Name = "Reader";
        reader.SelectedCharacter.Id = Guid.NewGuid();
        await game.AddPlayerAsync(hero).ConfigureAwait(false);
        await game.AddPlayerAsync(reader).ConfigureAwait(false);
        var league = new OlympiadLeague(game, this._rules, TimeProvider.System);
        var candidate = this._first with { Id = hero.SelectedCharacter.Id };
        Assert.That(await league.SetTitleAsync(candidate, await league.PreviewTitleAsync(1).ConfigureAwait(false), "real", 1).ConfigureAwait(false), Is.True);

        await league.HandleAsync(hero, "chat Costs {0}").ConfigureAwait(false);
        await league.HandleAsync(reader, "chat Not a Hero").ConfigureAwait(false);

        foreach (var receiver in new[] { hero, reader })
        {
            Mock.Get(receiver.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(p => p.ShowMessageAsync($"[Hero] {hero.Name}: Costs {{0}}", MessageType.BlueNormal), Times.Once);
            var chat = Mock.Get(receiver.ViewPlugIns.GetPlugIn<IChatViewPlugIn>()!);
            chat.Verify(p => p.ChatMessageAsync("$[Hero] Costs {0}", hero.Name, ChatMessageType.Gens), Times.Once);
            chat.Verify(p => p.ChatMessageAsync(It.IsAny<string>(), reader.Name, It.IsAny<ChatMessageType>()), Times.Never);
        }
    }

    /// <summary>Checks manual titles without wins, stale confirmation, removal and expiry.</summary>
    [Test]
    public async Task ManualTitlesAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        var candidate = this._second with { Id = player.SelectedCharacter!.Id };
        var clock = new Mock<TimeProvider>();
        var now = new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.Zero);
        clock.Setup(c => c.GetUtcNow()).Returns(() => now);
        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, this._first, this._second, this._first.Id)).ConfigureAwait(false);
        var league = new OlympiadLeague(game, this._rules, clock.Object);
        var leaders = await league.PreviewAsync().ConfigureAwait(false);
        Assert.That(await league.DeclareAsync(leaders.Monday, leaders.Current, leaders.Leaders).ConfigureAwait(false), Is.True);
        var initial = await league.PreviewTitleAsync(1).ConfigureAwait(false);
        Assert.That(await league.SetTitleAsync(candidate, initial, "test", 1).ConfigureAwait(false), Is.True);
        Assert.That(await league.SetTitleAsync(candidate, initial, "real", 24).ConfigureAwait(false), Is.False);
        var path = Path.Combine(this._rules.DirectoryPath, "public", "heroes-0.json");
        var board = await File.ReadAllTextAsync(path).ConfigureAwait(false);
        Assert.That(board, Does.Contain(candidate.Name).And.Not.Contain(candidate.Account.ToString()).And.Not.Contain(candidate.Id.ToString()));
        league = new OlympiadLeague(game, this._rules, clock.Object);
        var active = await league.PreviewTitleAsync(1).ConfigureAwait(false);
        Assert.That(active.Manual?.Wins, Is.Zero);
        Assert.That(league.IsHero(player), Is.True);
        Assert.That(league.HasHeroBenefits(player), Is.False);
        Assert.That(await league.SetTitleAsync(this._first, active, "remove", 0).ConfigureAwait(false), Is.False);
        now = now.AddHours(1);
        Assert.That(league.IsHero(player), Is.False);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(await File.ReadAllTextAsync(path).ConfigureAwait(false), Does.Contain(this._first.Name).And.Not.Contain(candidate.Name));
        Assert.That(await league.SetTitleAsync(candidate, initial, "real", 24).ConfigureAwait(false), Is.True);
        Assert.That(league.HasHeroBenefits(player), Is.True);
        var real = await league.PreviewTitleAsync(1).ConfigureAwait(false);
        Assert.That(real.Expires, Is.EqualTo(now.AddDays(1)));
        Assert.That(await league.SetTitleAsync(candidate, real, "remove", 0).ConfigureAwait(false), Is.True);
        Assert.That(league.HasHeroBenefits(player), Is.False);
        Assert.That(await league.PreviewTitleAsync(1).ConfigureAwait(false), Is.EqualTo(initial));
        now = now.AddDays(6);
        Assert.That(await league.SetTitleAsync(candidate, initial, "test", 24).ConfigureAwait(false), Is.True);
        Assert.That((await league.PreviewTitleAsync(1).ConfigureAwait(false)).Expires, Is.EqualTo(new DateTimeOffset(2026, 12, 13, 20, 0, 0, TimeSpan.Zero)));
    }

    /// <summary>Tests stage placement, promotion grouping and duplicate prevention.</summary>
    [Test]
    public async Task LorenciaStatuesAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var map = (await game.GetMapAsync(0).ConfigureAwait(false))!;
        game.Configuration.Monsters.Add(new BasicModel.MonsterDefinition { Number = 380, ObjectKind = NpcObjectKind.Statue });
        var promoted = new BasicModel.CharacterClass { Number = 2 };
        game.Configuration.CharacterClasses.Add(new BasicModel.CharacterClass { Number = 0, NextGenerationClass = promoted });
        game.Configuration.CharacterClasses.Add(promoted);
        game.Configuration.CharacterClasses.Add(new BasicModel.CharacterClass { Number = 4 });
        game.Configuration.CharacterClasses.Add(new BasicModel.CharacterClass { Number = 8, IsActive = false });
        foreach (var (x, y) in new (byte X, byte Y)[] { (139, 126), (142, 126), (139, 129) })
        {
            map.Terrain.ApplyTerrainAttribute(x, y, TerrainAttributeType.Blocked, true);
            map.Terrain.ApplyTerrainAttribute(x, y, TerrainAttributeType.Safezone, true);
        }

        var outfits = new Dictionary<byte, OlympiadOutfit>
        {
            [2] = new(new Character { Id = this._first.Id, Name = this._first.Name, CharacterClass = promoted }),
            [4] = new(new Character { Id = this._second.Id, Name = this._second.Name, CharacterClass = new CharacterClass { Number = 4 } }),
        };
        await OlympiadStatue.PlaceAsync(map, game.Configuration, outfits).ConfigureAwait(false);
        await OlympiadStatue.PlaceAsync(map, game.Configuration, outfits).ConfigureAwait(false);
        var statues = map.GetNpcsInRange(new(141, 128), 10).OfType<OlympiadStatue>().ToArray();
        Assert.That(statues.Select(s => s.Family.Number), Is.EquivalentTo(new byte[] { 2, 4 }));
        Assert.That(statues.All(s => s.Definition.Number == 380), Is.True);
        Assert.That(statues.All(s => !map.Terrain.WalkMap[s.Position.X, s.Position.Y]), Is.True);
        outfits.Remove(2);
        await OlympiadStatue.PlaceAsync(map, game.Configuration, outfits).ConfigureAwait(false);
        Assert.That(map.GetNpcsInRange(new(141, 128), 10).OfType<OlympiadStatue>().Single().HeroName, Is.EqualTo(this._second.Name));
    }

    /// <summary>Loads a saved outfit by identity and removes the display at the end of the title.</summary>
    [Test]
    public async Task OfflineHeroDisplayAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var map = (await game.GetMapAsync(0).ConfigureAwait(false))!;
        map.Terrain.SafezoneMap[139, 126] = true;
        foreach (short number in new short[] { 2, 8 })
        {
            game.Configuration.Maps.Add(new BasicModel.GameMapDefinition { Number = number, TerrainData = new byte[ushort.MaxValue + 3] });
        }

        var devias = (await game.GetMapAsync(2).ConfigureAwait(false))!;
        devias.Terrain.SafezoneMap[206, 43] = true;
        game.Configuration.Monsters.Add(new BasicModel.MonsterDefinition { Number = 380, ObjectKind = NpcObjectKind.Statue });
        var family = new BasicModel.CharacterClass { Number = 1 };
        game.Configuration.CharacterClasses.Add(family);
        using var context = game.PersistenceContextProvider.CreateNewContext();
        var account = context.CreateNew<Account>();
        var character = context.CreateNew<Character>();
        character.Name = "Offline";
        character.CharacterClass = family;
        character.Inventory = context.CreateNew<ItemStorage>();
        var sword = context.CreateNew<Item>();
        sword.Definition = new BasicModel.ItemDefinition { Group = 0, Number = 19 };
        sword.ItemSlot = InventoryConstants.LeftHandSlot;
        sword.Level = 9;
        character.Inventory.Items.Add(sword);
        var bagItem = context.CreateNew<Item>();
        bagItem.Definition = sword.Definition;
        bagItem.ItemSlot = InventoryConstants.EquippableSlotsCount;
        character.Inventory.Items.Add(bagItem);
        account.Characters.Add(character);
        var winner = this._first with { Account = account.GetId(), Id = character.Id, Name = character.Name };
        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, winner, this._second, winner.Id)).ConfigureAwait(false);
        var clock = new Mock<TimeProvider>();
        var now = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        clock.Setup(c => c.GetUtcNow()).Returns(() => now);
        var league = new OlympiadLeague(game, this._rules, clock.Object);
        await league.TickAsync().ConfigureAwait(false);
        var hall = await File.ReadAllTextAsync(Path.Combine(this._rules.DirectoryPath, "public", "heroes-0.json")).ConfigureAwait(false);
        using var heroes = JsonDocument.Parse(hall);
        var row = heroes.RootElement.GetProperty("rows")[0];
        Assert.That(row.GetProperty("name").GetString(), Is.EqualTo(character.Name));
        var equipment = row.GetProperty("equipment").EnumerateArray().Single();
        Assert.That(equipment.GetProperty("slot").GetByte(), Is.EqualTo(InventoryConstants.LeftHandSlot));
        Assert.That(equipment.GetProperty("number").GetInt32(), Is.EqualTo(19));
        Assert.That(equipment.GetProperty("level").GetInt32(), Is.EqualTo(9));
        Assert.That(hall, Does.Not.Contain(winner.Id.ToString()).And.Not.Contain(winner.Account.ToString()));
        Assert.That(map.GetNpcsInRange(new(139, 126), 2).OfType<OlympiadStatue>().Single().HeroName, Is.EqualTo(character.Name));
        Assert.That(devias.GetNpcsInRange(new(206, 43), 2).OfType<OlympiadStatue>().Single().HeroName, Is.EqualTo(character.Name));
        var tarkan = (await game.GetMapAsync(8).ConfigureAwait(false))!;
        tarkan.Terrain.SafezoneMap[194, 58] = true;
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(tarkan.GetNpcsInRange(new(194, 58), 2).OfType<OlympiadStatue>().Single().HeroName, Is.EqualTo(character.Name));
        now = now.AddDays(7);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(map.GetNpcsInRange(new(139, 126), 2).OfType<OlympiadStatue>(), Is.Empty);
        Assert.That(devias.GetNpcsInRange(new(206, 43), 2).OfType<OlympiadStatue>(), Is.Empty);
        Assert.That(tarkan.GetNpcsInRange(new(194, 58), 2).OfType<OlympiadStatue>(), Is.Empty);
    }

    /// <summary>Verifies the title changes at Tbilisi midnight, survives restarts and expires after an empty week.</summary>
    [Test]
    public async Task WeeklyTitleAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        player.SelectedCharacter!.Id = this._first.Id;
        await game.AddPlayerAsync(player).ConfigureAwait(false);
        var clock = new Mock<TimeProvider>();
        var midnight = new DateTimeOffset(2026, 12, 13, 20, 0, 0, TimeSpan.Zero);
        clock.Setup(c => c.GetUtcNow()).Returns(midnight.AddSeconds(-1));
        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, this._first, this._second, this._first.Id)).ConfigureAwait(false);
        var league = new OlympiadLeague(game, this._rules, clock.Object);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.False);
        clock.Setup(c => c.GetUtcNow()).Returns(midnight);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.True);
        var aura = player.MagicEffectList.VisibleEffects.Single(e => e.Id == 43);
        Assert.That(aura.PowerUpElements, Is.Empty);
        Assert.That(aura.Definition.InformObservers, Is.True);
        await player.MagicEffectList.ClearEffectsAfterDeathAsync().ConfigureAwait(false);
        Assert.That(player.MagicEffectList.ContainsEffect(43), Is.True);
        league = new OlympiadLeague(game, this._rules, clock.Object);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.True);
        var next = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday.AddDays(7));
        await next.RecordAsync(new OlympiadSeason.Match(next.Monday, this._first, this._second, this._second.Id)).ConfigureAwait(false);
        clock.Setup(c => c.GetUtcNow()).Returns(midnight.AddDays(7));
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.False);
        Assert.That(player.MagicEffectList.ContainsEffect(43), Is.False);
        player.SelectedCharacter.Id = this._second.Id;
        await league.UpdateAuraAsync(player).ConfigureAwait(false);
        Assert.That(player.MagicEffectList.ContainsEffect(43), Is.True);
        Assert.That(league.IsHero(player), Is.True);
        clock.Setup(c => c.GetUtcNow()).Returns(midnight.AddDays(14));
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.False);
    }

    /// <summary>Gives the hero boxes and a class weapon once, keeps the weapon out of matches and takes it back with the title.</summary>
    [Test]
    public async Task HeroRewardsAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        player.SelectedCharacter!.Id = this._first.Id;
        await game.AddPlayerAsync(player).ConfigureAwait(false);
        foreach (var profile in TestItemStatProfiles.Create().ItemStatProfiles)
        {
            game.Configuration.ItemStatProfiles.Add(profile);
        }

        var box = new BasicModel.ItemDefinition { Group = 14, Number = 11, Width = 1, Height = 1, Durability = 1 };
        var staff = new BasicModel.ItemDefinition { Group = 5, Number = 10, Width = 1, Height = 4, Durability = 50 };
        var sword = new BasicModel.ItemDefinition { Group = 0, Number = 19, Width = 1, Height = 4, Durability = 50, MaximumItemLevel = 15, Skill = new BasicModel.Skill() };
        var excellentDamage = new BasicModel.IncreasableItemOption { Id = Guid.NewGuid(), OptionType = ItemOptionTypes.Excellent, Number = 6 };
        var additionalDamage = new BasicModel.IncreasableItemOption { Id = Guid.NewGuid(), OptionType = ItemOptionTypes.Option, Number = 1 };
        additionalDamage.LevelDependentOptions.Add(new BasicModel.ItemOptionOfLevel { Level = 4 });
        var options = new BasicModel.ItemOptionDefinition();
        options.PossibleOptions.Add(excellentDamage);
        options.PossibleOptions.Add(additionalDamage);
        sword.PossibleItemOptions.Add(options);
        TestItemStatProfiles.ForItem(sword, game.Configuration);
        staff.QualifiedCharacters.Add(new BasicModel.CharacterClass { Id = Guid.NewGuid(), Number = 4 });
        var knight = new BasicModel.CharacterClass { Id = Guid.NewGuid(), Number = 0 };
        player.SelectedCharacter.CharacterClass = knight;
        sword.QualifiedCharacters.Add(knight);
        foreach (var definition in new[] { box, staff, sword })
        {
            game.Configuration.Items.Add(definition);
        }

        var clock = new Mock<TimeProvider>();
        var now = new DateTimeOffset(2026, 12, 13, 20, 0, 0, TimeSpan.Zero);
        clock.Setup(c => c.GetUtcNow()).Returns(() => now);
        var season = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await season.RecordAsync(new OlympiadSeason.Match(this._monday, this._first, this._second, this._first.Id)).ConfigureAwait(false);
        var league = new OlympiadLeague(game, this._rules, clock.Object);

        // A reward whose character can't be saved is taken back and the ledger reset, so it's given at the next attempt.
        league.Rewards.SaveProgress = _ => throw new InvalidOperationException("database down");
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.True);
        Assert.That(player.Inventory!.Items, Is.Empty, "taken back after the failed save");
        league.Rewards.SaveProgress = _ => ValueTask.FromResult(false);
        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(player.Inventory.Items, Is.Empty, "also when the save returns false");
        league.Rewards.SaveProgress = p => p.SaveProgressAsync();

        await league.SettleAsync(player).ConfigureAwait(false);
        var items = player.Inventory!.Items.ToList();
        Assert.That(items.Count(i => i.Definition == box && i.Level == 11), Is.EqualTo(5));
        var weapon = items.Single(i => i.Definition == sword);
        Assert.That(items.Any(i => i.Definition == staff), Is.False);
        Assert.That(weapon.Level, Is.EqualTo(9));
        Assert.That(weapon.HasSkill, Is.True);
        Assert.That(weapon.ItemOptions.Select(o => (o.ItemOption, o.Level)), Is.EquivalentTo(new[] { ((ItemOption?)additionalDamage, 4) }));
        Assert.That(league.Rewards.IsWeapon(weapon), Is.True);

        // A restart reads the ledger instead of rewarding again.
        league = new OlympiadLeague(game, this._rules, clock.Object);
        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(player.Inventory.Items.Count(), Is.EqualTo(6));

        await league.Rewards.SettleAsync(player, this._monday.AddDays(7), false, this._rules).ConfigureAwait(false);
        Assert.That(player.Inventory.Items.Contains(weapon), Is.False);
        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(player.Inventory.Items.Count(i => i.Definition == box), Is.EqualTo(5));
        weapon = player.Inventory.Items.Single(i => i.Definition == sword);

        // Changed rules exchange the weapon which was already handed out. Like a staff, it may have no skill.
        sword.Skill = null;
        foreach (var reward in this._rules.HeroWeapons)
        {
            reward.ItemLevel = 13;
            reward.ExcellentOptions = 32;
        }

        await league.SettleAsync(player).ConfigureAwait(false);
        Assert.That(player.Inventory.Items.Contains(weapon), Is.False);
        Assert.That(league.Rewards.IsWeapon(weapon), Is.False);
        weapon = player.Inventory.Items.Single(i => i.Definition == sword);
        Assert.That(weapon.Level, Is.EqualTo(13));
        Assert.That(weapon.HasSkill, Is.False);
        Assert.That(weapon.ItemOptions.Select(o => o.ItemOption), Is.EquivalentTo(new ItemOption[] { excellentDamage, additionalDamage }));
        Assert.That(league.Rewards.IsWeapon(weapon), Is.True);
        Assert.That(player.Inventory.Items.Count(i => i.Definition == box), Is.EqualTo(5));

        await player.Inventory.RemoveItemAsync(weapon).ConfigureAwait(false);
        await player.Inventory.AddItemAsync(InventoryConstants.LeftHandSlot, weapon).ConfigureAwait(false);
        Assert.That(league.Rewards.WearsWeapon(player), Is.True);

        var next = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday.AddDays(7));
        await next.RecordAsync(new OlympiadSeason.Match(next.Monday, this._first, this._second, this._second.Id)).ConfigureAwait(false);
        now = now.AddDays(7);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(league.IsHero(player), Is.False);
        Assert.That(player.Inventory.Items.Contains(weapon), Is.False);
        Assert.That(player.Inventory.Items.Count(i => i.Definition == box), Is.EqualTo(5));
    }

    /// <summary>Tests that buying a reward charges the character only once when the balance runs out.</summary>
    [Test]
    public async Task ShopAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        var offer = this._rules.Offers.First();
        var reward = new Persistence.BasicModel.ItemDefinition
        {
            Group = offer.ItemGroup,
            Number = offer.ItemNumber,
            Width = 1,
            Height = 1,
            Durability = 1,
        };
        game.Configuration.Items.Add(reward);
        player.Attributes!.TryAddStatAttribute(new MUnique.OpenMU.AttributeSystem.StatAttribute(OlympiadPlugIn.Coins, offer.Points));
        var league = new OlympiadLeague(game, this._rules, TimeProvider.System);
        await league.HandleAsync(player, $"buy {offer.Key}").ConfigureAwait(false);
        await league.HandleAsync(player, $"buy {offer.Key}").ConfigureAwait(false);
        Assert.That(player.Attributes[OlympiadPlugIn.Coins], Is.Zero);
        Assert.That(player.Inventory!.Items.Count(i => i.Definition == reward), Is.EqualTo(1));
    }

    /// <summary>Checks that all healing potions can be used in a match.</summary>
    /// <param name="number">The number of the potion in the item group 14.</param>
    [TestCase(0)] // Apple
    [TestCase(3)] // Large Healing Potion
    [TestCase(38)] // Small Complex Potion
    [TestCase(70)] // Elite Healing Potion
    [TestCase(94)] // Medium Elite Healing Potion
    public async Task PotionsWorkInMatchAsync(short number)
    {
        await using var game = (GameContext)GameContextTestHelper.CreateGameContext([new PlugInConfiguration
        {
            TypeId = typeof(OlympiadPlugIn).GUID,
            IsActive = true,
            CustomConfiguration = JsonSerializer.Serialize(new { this._rules.DirectoryPath }),
        }]);
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        var opponent = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        player.DuelRoom = new DuelRoom(new DuelArea(), player, opponent) { RestrictAssistance = true };
        var potion = new BasicModel.Item
        {
            Definition = new BasicModel.ItemDefinition { Group = 14, Number = number, Width = 1, Height = 1, Durability = 3 },
            Durability = 3,
        };
        var slot = (byte)(InventoryConstants.LastEquippableItemSlotIndex + 1);
        Assert.That(await player.Inventory!.AddItemAsync(slot, potion).ConfigureAwait(false), Is.True);

        await new ItemConsumeAction().HandleConsumeRequestAsync(player, slot, 0, FruitUsage.Undefined).ConfigureAwait(false);

        Assert.That(potion.Durability, Is.EqualTo(2));
    }

    /// <summary>Checks a match ending while the losing character is waiting to respawn.</summary>
    [Test]
    public async Task ReturnAfterRespawnAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        var map = player.CurrentMap!.Definition;
        var origin = player.Position;
        await OlympiadReturn.CaptureAsync(player).ConfigureAwait(false);
        player.IsAlive = false;
        await player.OlympiadReturn!.ReturnAsync(player).ConfigureAwait(false);
        await player.RespawnAtAsync(new ExitGate { Map = map, X1 = 12, X2 = 12, Y1 = 22, Y2 = 22 }).ConfigureAwait(false);
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        if (player.CurrentMap is null)
        {
            await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        }

        Assert.That(player.CurrentMap?.Definition, Is.SameAs(map));
        Assert.That(player.Position, Is.EqualTo(origin));
        Assert.That(player.OlympiadReturn, Is.Null);
    }

    /// <summary>Checks automatic pairing, forfeit, score and timed draw outcomes.</summary>
    /// <param name="forfeit">Whether the first player leaves.</param>
    /// <param name="differentMaps">Whether the opponent queues from another map.</param>
    /// <param name="scored">Whether the second player wins by score.</param>
    [TestCase(true, false, false)]
    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(false, true, true)]
    public async Task MatchmakingAsync(bool forfeit, bool differentMaps, bool scored)
    {
        var game = (GameContext)GameContextTestHelper.CreateGameContext();
        var first = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        var second = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        this._rules.Duration = TimeSpan.FromSeconds(2);
        var map = first.CurrentMap!.Definition;
        var area = new DuelArea { FirstPlayerGate = new ExitGate { Map = map }, SecondPlayerGate = new ExitGate { Map = map } };
        var config = new Mock<DuelConfiguration>();
        config.Setup(c => c.DuelAreas).Returns(new List<DuelArea> { area });
        game.Configuration.DuelConfiguration = config.Object;
        game.DuelRoomManager = new DuelRoomManager(config.Object);
        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.Zero));
        var league = new OlympiadLeague(game, this._rules, clock.Object);
        foreach (var (player, entry) in new[] { (first, this._first), (second, this._second) })
        {
            player.SelectedCharacter!.Id = entry.Id;
            player.Attributes!.TryAddStatAttribute(new MUnique.OpenMU.AttributeSystem.StatAttribute(OlympiadPlugIn.Coins, 0));
            player.Account = new Persistence.BasicModel.Account { Id = entry.Account, LoginName = entry.Name };
            player.IsAlive = true;
            await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
            await league.HandleAsync(player, "class").ConfigureAwait(false);
        }

        await league.TickAsync().ConfigureAwait(false);
        Assert.That(first.DuelRoom, Is.Null);
        Assert.That(second.DuelRoom, Is.Null);
        if (differentMaps)
        {
            var devias = new BasicModel.GameMapDefinition { Number = 2, TerrainData = new byte[ushort.MaxValue + 3] };
            game.Configuration.Maps.Add(devias);
            await second.WarpToAsync(new ExitGate { Map = devias, X1 = 42, X2 = 42, Y1 = 83, Y2 = 83 }).ConfigureAwait(false);
            await second.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
            Assert.That(second.CurrentMap?.Definition, Is.SameAs(devias));
            second.Attributes![Stats.Level] = 100;
            second.Money = 1000000;
            Assert.That(await second.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
        }

        // A registration which gets invalid is dropped once, with a message.
        var messages = Mock.Get(second.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!);
        await league.HandleAsync(second, "open").ConfigureAwait(false);
        second.Party = new Party(new PartyManager(5, new NullLogger<Party>()), 5, new NullLogger<Party>());
        await league.TickAsync().ConfigureAwait(false);
        await league.TickAsync().ConfigureAwait(false);
        messages.Verify(v => v.ShowMessageAsync(It.Is<string>(m => m.Contains("removed from the queue")), MessageType.BlueNormal), Times.Once);
        second.Party = null;

        var origin = second.CurrentMap;
        var position = second.Position;
        var money = second.Money;
        await league.HandleAsync(first, "open").ConfigureAwait(false);
        clock.Setup(c => c.GetUtcNow()).Returns(new DateTimeOffset(2026, 12, 7, 16, 1, 0, TimeSpan.Zero));
        await league.HandleAsync(second, "open").ConfigureAwait(false);
        clock.Setup(c => c.GetUtcNow()).Returns(new DateTimeOffset(2026, 12, 7, 16, 2, 30, TimeSpan.Zero));
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(first.DuelRoom, Is.Null, "The second registration hasn't waited the minimum time yet.");
        Assert.That(await league.GetQueueAsync().ConfigureAwait(false), Is.EqualTo(new[]
        {
            new OlympiadQueueEntry(first.Name, first.SelectedCharacter!.CharacterClass!.Number, TimeSpan.FromSeconds(150)),
            new OlympiadQueueEntry(second.Name, second.SelectedCharacter!.CharacterClass!.Number, TimeSpan.FromSeconds(90)),
        }));
        clock.Setup(c => c.GetUtcNow()).Returns(new DateTimeOffset(2026, 12, 7, 16, 3, 0, TimeSpan.Zero));
        second.IsAlive = false;
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(first.DuelRoom, Is.Null, "A dead player isn't drawn.");
        second.IsAlive = true;
        await first.WarpToAsync(new ExitGate { Map = map }).ConfigureAwait(false);
        Assert.That(first.CurrentMap, Is.Null);
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(second.DuelRoom, Is.Null, "A player who changes the map isn't drawn.");
        await first.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);

        // Both registrations survived.
        await league.TickAsync().ConfigureAwait(false);
        Assert.That(first.DuelRoom, Is.Not.Null);
        Assert.That(first.DuelRoom, Is.SameAs(second.DuelRoom));
        Assert.That(await league.GetQueueAsync().ConfigureAwait(false), Is.Empty, "Paired players don't wait any more.");
        await first.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await second.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        Assert.That(second.CurrentMap?.Definition, Is.SameAs(map));
        Assert.That(second.Attributes![Stats.IsMuHelperActive], Is.Zero);
        Assert.That(() => first.DuelRoom?.State, Is.EqualTo(DuelState.DuelStarted).After(9000, 100));
        if (forfeit)
        {
            await first.DuelRoom!.CancelDuelAsync(first).ConfigureAwait(false);
        }

        if (scored && first.DuelRoom is { } room)
        {
            if (room.Requester == second)
            {
                room.ScoreRequester = 1;
            }
            else
            {
                room.ScoreOpponent = 1;
            }
        }

        Assert.That(() => first.DuelRoom, Is.Null.After(scored ? 15000 : 5000, 50));
        await first.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await second.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        Assert.That(second.CurrentMap, Is.SameAs(origin));
        Assert.That(second.Position, Is.EqualTo(position));
        Assert.That(first.Attributes![Stats.IsMuHelperActive], Is.Zero);
        Assert.That(second.Attributes![Stats.IsMuHelperActive], Is.EqualTo(differentMaps ? 1 : 0));
        Assert.That(second.Money, Is.EqualTo(money));
        await second.MuHelper.StopAsync().ConfigureAwait(false);
        var saved = new OlympiadSeason(this._rules.DirectoryPath, 0, this._monday);
        await saved.LoadAsync().ConfigureAwait(false);
        Assert.That(saved.Played(this._first.Id, this._monday), Is.EqualTo(1));
        var publication = await File.ReadAllTextAsync(Path.Combine(this._rules.DirectoryPath, "public", "olympiad-0.json")).ConfigureAwait(false);
        using var board = JsonDocument.Parse(publication);
        var rows = board.RootElement.GetProperty("rows").EnumerateArray().ToArray();
        Assert.That(rows.Select(r => r.GetProperty("totalScore").GetInt32()), Is.EqualTo(saved.Ranking(this._rules).Select(s => s.Points)));
        Assert.That(rows.Select(r => r.GetProperty("rank").GetInt32()), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(publication, Does.Not.Contain(this._first.Account.ToString()).And.Not.Contain(this._second.Id.ToString()));
        clock.Setup(c => c.GetUtcNow()).Returns(new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero));
        await league.TickAsync().ConfigureAwait(false);
        using var reset = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(this._rules.DirectoryPath, "public", "olympiad-0.json")).ConfigureAwait(false));
        Assert.That(reset.RootElement.GetProperty("rows").GetArrayLength(), Is.Zero);
        if (forfeit || scored)
        {
            Assert.That(saved.Heroes(this._rules).Single().Player.Id, Is.EqualTo(this._second.Id));
        }
        else
        {
            Assert.That(saved.Heroes(this._rules), Is.Empty);
            Assert.That(first.Attributes![OlympiadPlugIn.Coins], Is.EqualTo(this._rules.ParticipationCoins));
            Assert.That(second.Attributes![OlympiadPlugIn.Coins], Is.EqualTo(this._rules.ParticipationCoins));
        }
    }
}

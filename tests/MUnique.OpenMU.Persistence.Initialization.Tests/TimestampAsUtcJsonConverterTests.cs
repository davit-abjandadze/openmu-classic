// <copyright file="TimestampAsUtcJsonConverterTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using System.Text.Json;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Persistence.EntityFramework.Json;

/// <summary>
/// Tests for the <see cref="TimestampAsUtcJsonConverter"/>.
/// </summary>
[TestFixture]
public class TimestampAsUtcJsonConverterTests
{
    /// <summary>
    /// Tests that a timestamp with an offset, as postgres provides a <c>timestamp with time zone</c> in json,
    /// is read as UTC, independent of the time zone of the host.
    /// </summary>
    /// <param name="timestamp">The timestamp, as postgres provides it in json.</param>
    [TestCase("2026-12-02T22:08:00+04:00")]
    [TestCase("2026-12-02T18:08:00+00:00")]
    [TestCase("2026-12-02T13:08:00-05:00")]
    [TestCase("2026-12-02T18:08:00Z")]
    public void TimestampWithOffsetIsReadAsUtc(string timestamp)
    {
        var result = JsonSerializer.Deserialize<DateTime>($"\"{timestamp}\"", CreateOptions());

        Assert.That(result.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(result, Is.EqualTo(new DateTime(2026, 12, 2, 18, 8, 0, DateTimeKind.Utc)));
    }

    /// <summary>
    /// Tests that a timestamp without offset (<c>timestamp without time zone</c>) is kept as it is.
    /// </summary>
    [Test]
    public void TimestampWithoutOffsetIsKept()
    {
        var result = JsonSerializer.Deserialize<DateTime>("\"2026-12-02T18:08:00\"", CreateOptions());

        Assert.That(result.Kind, Is.EqualTo(DateTimeKind.Unspecified));
        Assert.That(result, Is.EqualTo(new DateTime(2026, 12, 2, 18, 8, 0, DateTimeKind.Unspecified)));
    }

    /// <summary>
    /// Tests that a nullable <see cref="DateTime"/> is read, too.
    /// </summary>
    [Test]
    public void NullableTimestampIsRead()
    {
        var options = CreateOptions();

        Assert.That(JsonSerializer.Deserialize<DateTime?>("\"2026-12-02T22:08:00+04:00\"", options)?.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(JsonSerializer.Deserialize<DateTime?>("null", options), Is.Null);
    }

    /// <summary>
    /// Tests that an expired grant which was loaded from json is not valid anymore, in every time zone of postgres.
    /// Before, it stayed valid for the offset of the host, when that is ahead of UTC.
    /// </summary>
    /// <param name="validUntil">The end of the grant (18:08 UTC), as postgres provides it in json.</param>
    [TestCase("2026-12-02T22:08:00+04:00")]
    [TestCase("2026-12-02T18:08:00+00:00")]
    public void ExpiredGrantIsInvalid(string validUntil)
    {
        var grant = new AccountAttributeGrant
        {
            ValidUntil = JsonSerializer.Deserialize<DateTime?>($"\"{validUntil}\"", CreateOptions()),
        };

        Assert.That(grant.IsValidAt(new DateTime(2026, 12, 2, 18, 9, 0, DateTimeKind.Utc)), Is.False);
        Assert.That(grant.IsValidAt(new DateTime(2026, 12, 2, 18, 7, 0, DateTimeKind.Utc)), Is.True);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new TimestampAsUtcJsonConverter());
        return options;
    }
}

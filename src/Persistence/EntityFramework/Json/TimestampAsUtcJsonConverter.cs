// <copyright file="TimestampAsUtcJsonConverter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.EntityFramework.Json;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// This converter reads a postgres <c>timestamp with time zone</c> as <see cref="DateTime"/> of kind <see cref="DateTimeKind.Utc"/>.
/// </summary>
/// <remarks>
/// Postgres provides such a timestamp in json with the offset of the session time zone, e.g. "2026-12-02T22:08:00+04:00".
/// The default converter reads it as local time of the host (<see cref="DateTimeKind.Local"/>), so comparing it with
/// <see cref="DateTime.UtcNow"/> is off by the offset of the host, and Npgsql refuses to write it back.
/// Npgsql itself reads these columns as UTC, so this converter does the same for the objects which are loaded by json.
/// Timestamps without offset (<c>timestamp without time zone</c>) are kept as they are.
/// </remarks>
public class TimestampAsUtcJsonConverter : JsonConverter<DateTime>
{
    /// <inheritdoc />
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetDateTime();
        return value.Kind == DateTimeKind.Local
            ? reader.GetDateTimeOffset().UtcDateTime
            : value;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

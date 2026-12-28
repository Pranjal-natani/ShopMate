using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ShopMate.Data.Database;

/// <summary>Stores DateTime values as they are (UTC) and marks values read from the database as UTC.</summary>
internal sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

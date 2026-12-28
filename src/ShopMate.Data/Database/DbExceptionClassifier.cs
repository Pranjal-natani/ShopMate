using System.Text.RegularExpressions;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ShopMate.Data.Database;

internal static partial class DbExceptionClassifier
{
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int DeadlockVictimNumber = 1205;

    private static readonly int[] UniqueViolationNumbers = [DuplicateKeyInUniqueIndex, UniqueConstraintViolation];

    /// <summary>True when SQL Server rejected the save because of a unique index or constraint.</summary>
    public static bool IsUniqueViolation(DbUpdateException exception, out string? indexName)
    {
        indexName = null;
        if (exception.InnerException is not SqlException sql || !UniqueViolationNumbers.Contains(sql.Number))
        {
            return false;
        }

        Match match = IndexNamePattern().Match(sql.Message);
        indexName = match.Success ? match.Groups["name"].Value : null;
        return true;
    }

    /// <summary>
    /// True when SQL Server chose this request as a deadlock victim. SQL Server has already rolled the whole
    /// transaction back, so nothing was saved and the request can safely be retried.
    /// </summary>
    public static bool IsDeadlock(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: DeadlockVictimNumber })
            {
                return true;
            }
        }

        return false;
    }

    // The index name is for diagnostics only. Classification relies on the error number, so a localized message
    // text cannot turn a duplicate into an unexpected error.
    [GeneratedRegex("(?:unique index|constraint) '(?<name>[^']+)'", RegexOptions.IgnoreCase)]
    private static partial Regex IndexNamePattern();
}

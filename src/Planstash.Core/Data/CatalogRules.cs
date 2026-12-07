using System.Globalization;
using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;

namespace Planstash.Core.Data;

internal static class CatalogRules
{
    public static void RequireInitialized(SqliteConnection c)
    {
        if (c.Scalar<long>("SELECT (SELECT COUNT(*) FROM roots) + (SELECT COUNT(*) FROM plans)") == 0)
            throw new PlanstashException("not_initialized", "No folder is tracked yet. Run: planstash scan <folder>");
    }

    public static bool Matches(string? query, params string?[] fields) =>
        string.IsNullOrWhiteSpace(query)
        || fields.Any(f => f is not null
            && CultureInfo.InvariantCulture.CompareInfo.IndexOf(f, query.Trim(), CompareOptions.IgnoreCase) >= 0);

    public static T Write<T>(this SqliteDatabase db, Func<SqliteConnection, SqliteTransaction, T> action)
    {
        try
        {
            using var c = db.Open();
            using var tx = c.BeginTransaction();
            var result = action(c, tx);
            tx.Commit();
            return result;
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
        {
            throw new PlanstashException("busy", "The catalog is busy. Try again.", retryable: true);
        }
    }
}

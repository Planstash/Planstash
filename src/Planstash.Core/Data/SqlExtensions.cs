using Microsoft.Data.Sqlite;

namespace Planstash.Core.Data;

internal static class SqlExtensions
{
    public static SqliteCommand Command(this SqliteConnection connection, string sql, SqliteTransaction? tx, params (string, object?)[] args)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = tx;
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    public static int Execute(this SqliteConnection c, string sql, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var command = c.Command(sql, tx, args);
        return command.ExecuteNonQuery();
    }

    public static T? Scalar<T>(this SqliteConnection c, string sql, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var command = c.Command(sql, tx, args);
        return command.ExecuteScalar() is { } value and not DBNull ? (T)value : default;
    }

    public static List<T> Query<T>(this SqliteConnection c, string sql, Func<SqliteDataReader, T> map, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var command = c.Command(sql, tx, args);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    public static string? Text(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public static long? Long(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);

    public static string Now() => DateTime.UtcNow.ToString("O");

    public static void Touch(this SqliteConnection c, SqliteTransaction tx) =>
        c.Execute("UPDATE meta SET value = value + 1 WHERE key = 'change_seq'", tx);

    public static void AddEvent(this SqliteConnection c, SqliteTransaction tx, long plan, string? from, string to, string actor, string? note) =>
        c.Execute("INSERT INTO events (plan_id, at, from_status, to_status, actor, note) VALUES ($p, $at, $f, $t, $a, $n)", tx,
            ("$p", plan), ("$at", Now()), ("$f", from), ("$t", to), ("$a", actor), ("$n", note));
}

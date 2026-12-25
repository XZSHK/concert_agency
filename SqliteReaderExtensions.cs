using System;
using Microsoft.Data.Sqlite;

namespace Avalon;

public static class SqliteReaderExtensions
{
    public static string GetString(this SqliteDataReader reader, string name) =>
        reader.GetString(reader.GetOrdinal(name));

    public static int GetInt32(this SqliteDataReader reader, string name) =>
        reader.GetInt32(reader.GetOrdinal(name));

    public static long GetInt64(this SqliteDataReader reader, string name) =>
        reader.GetInt64(reader.GetOrdinal(name));

    public static decimal GetDecimal(this SqliteDataReader reader, string name) =>
        reader.GetDecimal(reader.GetOrdinal(name));

    public static double GetDouble(this SqliteDataReader reader, string name) =>
        reader.GetDouble(reader.GetOrdinal(name));

    public static bool GetBoolean(this SqliteDataReader reader, string name) =>
        reader.GetBoolean(reader.GetOrdinal(name));

    public static DateTime GetDateTime(this SqliteDataReader reader, string name) =>
        reader.GetDateTime(reader.GetOrdinal(name));

    public static bool IsDBNull(this SqliteDataReader reader, string name) =>
        reader.IsDBNull(reader.GetOrdinal(name));
}

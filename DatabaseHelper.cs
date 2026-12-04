using System;
using MySql.Data.MySqlClient;

namespace Avalon;








public static class DatabaseHelper
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("CONCERT_DB_CONNECTION")
        ?? "Server=localhost;Database=Concert_Agency;Uid=root;Pwd=";

    public static string GetConnectionString() => ConnectionString;

    
    public static MySqlConnection GetConnection()
    {
        var connection = new MySqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }
}

using System;
using MySql.Data.MySqlClient;

namespace Avalon.Services;

/// <summary>
/// Журнал приложения (таблица app_logs): входы, блокировки, переходы FSM,
/// создание брони, операции сотрудников. Используется менеджером в разделе «Логи».
/// </summary>
public static class AppLogger
{
    public const string Info = "INFO";
    public const string Warn = "WARN";
    public const string Error = "ERROR";

    /// <summary>Записать событие в журнал. Ошибки журналирования глушим — они не должны ронять бизнес-операции.</summary>
    public static void Log(string level, string source, string message, string? actor = null)
    {
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                "INSERT INTO app_logs (level, source, message, actor) VALUES (@l, @s, @m, @a)", conn);
            cmd.Parameters.AddWithValue("@l", level);
            cmd.Parameters.AddWithValue("@s", source);
            string msg = message ?? "";
            cmd.Parameters.AddWithValue("@m", msg.Length > 1000 ? msg.Substring(0, 1000) : msg);
            cmd.Parameters.AddWithValue("@a", (object?)actor ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // журнал не должен ломать приложение
        }
    }
}

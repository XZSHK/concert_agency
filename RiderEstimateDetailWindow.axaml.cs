using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Data.Sqlite;
using System;

namespace Avalon;

public partial class RiderEstimateDetailWindow : Window
{
    public RiderEstimateDetailWindow(int estimateId)
    {
        InitializeComponent();
        LoadDetails(estimateId);
    }

    private void LoadDetails(int estimateId)
    {
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new SqliteCommand(
                @"SELECT id, title, sound, light, backline, transport, accommodation,
                         catering, insurance, other, total, created_at
                  FROM rider_estimates WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", estimateId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
            {
                TxtDetailTitle.Text = "Не найдено";
                return;
            }

            TxtDetailTitle.Text = reader.IsDBNull(reader.GetOrdinal("title"))
                ? "" : reader.GetString("title");
            TxtDetailSound.Text = FormatMoney(reader, "sound");
            TxtDetailLight.Text = FormatMoney(reader, "light");
            TxtDetailBackline.Text = FormatMoney(reader, "backline");
            TxtDetailTransport.Text = FormatMoney(reader, "transport");
            TxtDetailAccommodation.Text = FormatMoney(reader, "accommodation");
            TxtDetailCatering.Text = FormatMoney(reader, "catering");
            TxtDetailInsurance.Text = FormatMoney(reader, "insurance");
            TxtDetailOther.Text = FormatMoney(reader, "other");
            TxtDetailTotal.Text = FormatMoney(reader, "total");

            var createdAt = reader.GetDateTime("created_at");
            TxtDetailCreatedAt.Text = createdAt.ToString("dd.MM.yyyy HH:mm");
        }
        catch (Exception ex)
        {
            TxtDetailTitle.Text = "Ошибка загрузки: " + ex.Message;
        }
    }

    private static string FormatMoney(SqliteDataReader reader, string column)
    {
        if (reader.IsDBNull(reader.GetOrdinal(column)))
            return "0,00 \u20BD";
        var value = reader.GetDecimal(column);
        return value.ToString("N2") + " \u20BD";
    }

    private void BtnClose_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}

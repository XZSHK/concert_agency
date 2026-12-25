using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Microsoft.Data.Sqlite;
using System;
using System.Linq;
using Avalon.Core;

namespace Avalon;

public partial class RegisterWindow : Window
{
    private bool _isUpdatingPhone = false;
    private bool _isUpdatingName = false;

    public RegisterWindow()
    {
        InitializeComponent();
    }

    private void BtnTogglePassword_Click(object? sender, RoutedEventArgs e)
    {
        
        TxtPassword.PasswordChar = TxtPassword.PasswordChar == '*' ? '\0' : '*';
    }

    
    private void TxtPhone_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingPhone) return;
        _isUpdatingPhone = true;

        string formatted = InputMasks.FormatPhone(TxtPhone.Text);
        TxtPhone.Text = formatted;
        TxtPhone.CaretIndex = formatted.Length;

        _isUpdatingPhone = false;
    }

    
    private void TxtFullName_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingName) return;
        _isUpdatingName = true;

        string cleaned = InputMasks.FormatFullName(TxtFullName.Text);
        if (cleaned != TxtFullName.Text)
        {
            TxtFullName.Text = cleaned;
            TxtFullName.CaretIndex = cleaned.Length;
        }

        _isUpdatingName = false;
    }

    private void BtnRegister_Click(object? sender, RoutedEventArgs e)
    {
        string fullName = TxtFullName.Text?.Trim() ?? "";
        string email = TxtEmail.Text?.Trim() ?? "";
        string phone = TxtPhone.Text?.Trim() ?? "";
        string password = TxtPassword.Text?.Trim() ?? "";
        bool hasPromo = ChkPromo.IsChecked ?? false;

        TxtMessage.IsVisible = false;

        if (!InputMasks.IsValidFullName(fullName))
        {
            ShowMessage("Введите Фамилию и Имя (например: Иванов Иван)", false);
            return;
        }

        if (string.IsNullOrEmpty(email))
        {
            ShowMessage("Заполните Email", false);
            return;
        }

        if (!InputMasks.IsValidEmail(email))
        {
            ShowMessage("Введите корректный Email (например: example@mail.ru)", false);
            return;
        }

        if (!InputMasks.IsCompletePhone(phone))
        {
            ShowMessage("Введите телефон полностью: +7 (999) 123-45-67", false);
            return;
        }

        if (password.Length < 6)
        {
            ShowMessage("Пароль должен содержать минимум 6 символов", false);
            return;
        }

        try
        {
            using var connection = DatabaseHelper.GetConnection();

            
            using (var checkCmd = new SqliteCommand(
                "SELECT COUNT(*) FROM ticket_buyers WHERE email = @email", connection))
            {
                checkCmd.Parameters.AddWithValue("@email", email);
                if ((long)checkCmd.ExecuteScalar()! > 0)
                {
                    ShowMessage("Пользователь с таким Email уже существует", false);
                    return;
                }
            }

            
            long newBuyerId;
            using (var cmd = new SqliteCommand(
                @"INSERT INTO ticket_buyers (full_name, email, phone, has_promo_subscription, password)
                  VALUES (@fullName, @email, @phone, @hasPromo, @password)", connection))
            {
                cmd.Parameters.AddWithValue("@fullName", fullName);
                cmd.Parameters.AddWithValue("@email", email);
                cmd.Parameters.AddWithValue("@phone", phone);
                cmd.Parameters.AddWithValue("@hasPromo", hasPromo);
                
                cmd.Parameters.AddWithValue("@password", PasswordHasher.Hash(password));
                cmd.ExecuteNonQuery();
                using var idCmd = new SqliteCommand("SELECT last_insert_rowid();", connection);
                newBuyerId = Convert.ToInt64(idCmd.ExecuteScalar());
            }

            var dashboard = new DashboardWindow((int)newBuyerId, fullName, "Клиент");
            dashboard.Show();

            if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = dashboard;
                var loginWindow = desktop.Windows.FirstOrDefault(w => w is MainWindow);
                if (loginWindow != null) loginWindow.Close();
            }

            this.Close();
        }
        catch (Exception ex)
        {
            ShowMessage($"Ошибка БД: {ex.Message}", false);
        }
    }

    private void BtnBack_Click(object? sender, RoutedEventArgs e)
    {
        this.Close();
    }

    private void ShowMessage(string message, bool isSuccess)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = isSuccess ? Brushes.LightGreen : Brushes.Red;
        TxtMessage.IsVisible = true;
    }
}

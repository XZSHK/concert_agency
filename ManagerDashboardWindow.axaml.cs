using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Input;
using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Collections;
using Avalon.Core;
using Avalon.Services;

namespace Avalon;

public class OrderData
{
    public long Id { get; set; }
    public int EventId { get; set; }
    public string OrderRef { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string ArtistName { get; set; } = "";
    public DateTime EventDate { get; set; }
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = "";

    // Доступность действий по FSM (кнопки в таблице включены ровно тогда, когда переход легален).
    public bool CanPay => Status == OrderStatus.Booking;
    public bool CanIssue => Status == OrderStatus.Paid;
    public bool CanControl => Status == OrderStatus.Issued;
    public bool CanRefund => OrderStateMachine.CanRefund(Status, EventDate, DateTime.Now);
}


/// <summary>Элемент выпадающего списка «Концерт» в кабинете менеджера.</summary>
public class OrderFilterOption
{
    public int? Id { get; set; }
    public string Title { get; set; } = "";
}

public class HallInfoData
{
    public int Id { get; set; }
    public string HallName { get; set; } = "";
    public string City { get; set; } = "";
    public int ParterreCapacity { get; set; }
    public int VipCapacity { get; set; }
    public decimal RentPerDay { get; set; }
}

public class StatStatusData
{
    public string Status { get; set; } = "";
    public int Count { get; set; }
    public decimal Sum { get; set; }
}

public class StatConcertData
{
    public string ArtistName { get; set; } = "";
    public DateTime EventDate { get; set; }
    public int OrdersCount { get; set; }
    public decimal Revenue { get; set; }
    public int Tickets { get; set; }
}

public class QuotaEventData
{
    public int Id { get; set; }
    public string ArtistName { get; set; } = "";
    public DateTime EventDate { get; set; }
    public string HallName { get; set; } = "";
    public int ParterreCapacity { get; set; }
    public int VipCapacity { get; set; }
    public string DisplayTitle => $"{EventDate:dd.MM.yyyy HH:mm} — {ArtistName}";
}

public class LogEntryData
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Level { get; set; } = "";
    public string Source { get; set; } = "";
    public string Message { get; set; } = "";
    public string Actor { get; set; } = "";
}

public partial class ManagerDashboardWindow : Window
{
    private readonly List<OrderData> _allOrders = new();
    private readonly DataGridCollectionView _ordersView;
    private bool _isUpdatingFilter = false;
    private string _name = "";
    private string? _login;
    private bool _isUpdatingQuota = false;

    public ObservableCollection<HallInfoData> Halls { get; } = new();
    public ObservableCollection<StatStatusData> StatsByStatus { get; } = new();
    public ObservableCollection<StatConcertData> StatsByConcert { get; } = new();
    public ObservableCollection<LogEntryData> Logs { get; } = new();
    private readonly DataGridCollectionView _logsView;

    public ManagerDashboardWindow()
    {
        InitializeComponent();

        _ordersView = new DataGridCollectionView(_allOrders)
        {
            Filter = ApplyFilter,
        };
        GridOrders.ItemsSource = _ordersView;
        GridOrders.LoadingRow += GridOrders_LoadingRow;
        GridOrders.UnloadingRow += GridOrders_UnloadingRow;

        // Элементы фильтра по статусам (ТЗ: фильтрация по статусам)
        CmbStatusFilter.ItemsSource = new List<string>
        {
            "Все статусы",
            OrderStatus.Booking,
            OrderStatus.Paid,
            OrderStatus.Issued,
            OrderStatus.EntryPassed,
            OrderStatus.Refund,
        };
        CmbStatusFilter.SelectedIndex = 0;

        GridHalls.ItemsSource = Halls;
        GridStatsByStatus.ItemsSource = StatsByStatus;
        GridStatsByConcert.ItemsSource = StatsByConcert;

        CmbQuotaEvents.SelectionChanged += CmbQuotaEvents_SelectionChanged;

        // Важно: сначала создаём фильтр и привязываем, потом SelectedIndex —
        // он синхронно вызовет SelectionChanged → _logsView.Refresh().
        _logsView = new DataGridCollectionView(Logs) { Filter = ApplyLogFilter };
        GridLogs.ItemsSource = _logsView;
        CmbLogLevel.ItemsSource = new List<string> { "Все", "INFO", "WARN", "ERROR" };
        CmbLogLevel.SelectedIndex = 0;

        LoadEventFilter();
        LoadLogSources();

        this.Opened += (s, e) => { LoadData(); LoadProfile(); };
    }

    public ManagerDashboardWindow(string name, string? login = null) : this()
    {
        _name = name;
        _login = login;
        TxtUserName.Text = name;
    }

    // ---------- Мгновенная фильтрация (поиск + статус + дата) ----------

    private string? CurrentDateFilter =>
        string.IsNullOrWhiteSpace(TxtFilterDate.Text) ? null : TxtFilterDate.Text.Trim();

    private bool ApplyFilter(object item)
    {
        if (item is not OrderData o) return false;

        // Поиск по номеру / покупателю / концерту
        string search = TxtSearch?.Text?.Trim() ?? "";
        if (search.Length > 0)
        {
            bool matches =
                o.OrderRef.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                o.BuyerName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                o.ArtistName.Contains(search, StringComparison.OrdinalIgnoreCase);
            if (!matches) return false;
        }

        // Фильтр по концерту (выпадающий список из concert_events)
        if (CmbEventFilter?.SelectedItem is OrderFilterOption concert && concert.Id.HasValue &&
            o.EventId != concert.Id.Value)
            return false;

        // Фильтр по статусу
        if (CmbStatusFilter?.SelectedItem is string status && status != "Все статусы" &&
            o.Status != status)
            return false;

        // Фильтр по дате концерта (дд.мм.гггг)
        string? dateFilter = CurrentDateFilter;
        if (!string.IsNullOrWhiteSpace(dateFilter) &&
            InputMasks.TryParseDate(dateFilter, out DateTime filterDate))
        {
            if (o.EventDate.Date != filterDate.Date) return false;
        }

        return true;
    }

    private void RefreshFilters()
    {
        _ordersView.Refresh();
    }

    // ---------- Загрузка данных ----------

    private void LoadData()
    {
        try
        {
            using var conn = DatabaseHelper.GetConnection();

            string query = @"
                SELECT o.id, o.order_reference, o.total_amount, o.status,
                       b.full_name as buyer_name, e.artist_group_name, e.event_date, e.id AS event_id
                FROM ticket_orders o
                JOIN ticket_buyers b ON o.buyer_id = b.id
                JOIN concert_events e ON o.event_id = e.id
                ORDER BY o.order_datetime DESC";

            using var cmd = new MySqlCommand(query, conn);
            using var reader = cmd.ExecuteReader();

            _allOrders.Clear();
            while (reader.Read())
            {
                _allOrders.Add(new OrderData
                {
                    Id = reader.GetInt64("id"),
                    OrderRef = reader.IsDBNull(reader.GetOrdinal("order_reference")) ? "" : reader.GetString("order_reference"),
                    BuyerName = reader.IsDBNull(reader.GetOrdinal("buyer_name")) ? "" : reader.GetString("buyer_name"),
                    ArtistName = reader.IsDBNull(reader.GetOrdinal("artist_group_name")) ? "" : reader.GetString("artist_group_name"),
                    EventId = reader.GetInt32("event_id"),
                    EventDate = reader.GetDateTime("event_date"),
                    TotalAmount = reader.GetDecimal("total_amount"),
                    Status = reader.IsDBNull(reader.GetOrdinal("status")) ? "" : reader.GetString("status"),
                });
            }

            _ordersView.Refresh();
        }
        catch (Exception ex)
        {
            ShowMessage($"Ошибка БД: {ex.Message}", false);
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"LoadData: {ex}", _login);
        }
    }

    private void CmbEventFilter_SelectionChanged(object? sender, SelectionChangedEventArgs e) => RefreshFilters();
    private void CmbLogSource_SelectionChanged(object? sender, SelectionChangedEventArgs e) => _logsView?.Refresh();

    // Выпадающий список «Концерт»: «Все концерты» + записи concert_events (дата — артист)
    private void LoadEventFilter()
    {
        var items = new List<OrderFilterOption> { new() { Id = null, Title = "Все концерты" } };
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                "SELECT id, artist_group_name, event_date FROM concert_events ORDER BY event_date", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(new OrderFilterOption
                {
                    Id = reader.GetInt32("id"),
                    Title = $"{reader.GetDateTime("event_date"):dd.MM.yyyy HH:mm} — {reader.GetString("artist_group_name")}"
                });
        }
        catch (Exception ex)
        {
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Список концертов (фильтр): {ex.Message}", _login);
        }
        CmbEventFilter.ItemsSource = items;
        CmbEventFilter.SelectedIndex = 0;
    }

    // Выпадающий список «Источник» в журналах: «Все источники» + DISTINCT source из app_logs
    private void LoadLogSources()
    {
        var items = new List<string> { "Все источники" };
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand("SELECT DISTINCT source FROM app_logs ORDER BY source", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(reader.GetString("source"));
        }
        catch (Exception ex)
        {
            // app_logs может быть недоступна в старой БД — оставляем «Все источники»
            Console.WriteLine($"Источники логов: {ex.Message}");
        }
        CmbLogSource.ItemsSource = items;
        CmbLogSource.SelectedIndex = 0;
    }

    // ---------- Обработчики панели инструментов ----------

    private void TxtSearch_TextChanged(object? sender, TextChangedEventArgs e) => RefreshFilters();

    private void CmbStatusFilter_SelectionChanged(object? sender, SelectionChangedEventArgs e) => RefreshFilters();

    // Маска даты: дд.мм.гггг (автоточка) + мгновенный фильтр.
    private void TxtFilterDate_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingFilter) return;
        _isUpdatingFilter = true;

        string formatted = InputMasks.FormatDate(TxtFilterDate.Text);
        TxtFilterDate.Text = formatted;
        TxtFilterDate.CaretIndex = formatted.Length;

        _isUpdatingFilter = false;
        RefreshFilters();
    }

    private void BtnClearFilter_Click(object? sender, RoutedEventArgs e)
    {
        TxtFilterDate.Text = "";
        RefreshFilters();
    }

    private void BtnRefresh_Click(object? sender, RoutedEventArgs e) => LoadData();

    // ---------- Цветовая индикация критических состояний ----------

    private static readonly string[] StatusRowClasses = { "order-critical", "order-refund", "order-done" };

    private void GridOrders_LoadingRow(object? sender, DataGridRowEventArgs e)
    {
        e.Row.Classes.Remove("order-critical");
        e.Row.Classes.Remove("order-refund");
        e.Row.Classes.Remove("order-done");

        if (e.Row.DataContext is not OrderData order) return;

        switch (order.Status)
        {
            case OrderStatus.Booking: e.Row.Classes.Add("order-critical"); break;   // неоплаченная бронь — критично
            case OrderStatus.Refund: e.Row.Classes.Add("order-refund"); break;      // возврат — выделяем красноватым
            case OrderStatus.EntryPassed: e.Row.Classes.Add("order-done"); break;   // закрытый — зелёным
        }
    }

    private void GridOrders_UnloadingRow(object? sender, DataGridRowEventArgs e)
    {
        foreach (var cls in StatusRowClasses)
            e.Row.Classes.Remove(cls);
    }

    // ---------- Действия по FSM ----------

    private void BtnPay_Click(object? sender, RoutedEventArgs e) =>
        RunFsmAction(sender, order =>
        {
            OrderService.ChangeStatus(order.Id, OrderStatus.Paid);
            ShowMessage($"Заказ {order.OrderRef}: статус 'Оплачен'.", true);
        });

    private void BtnIssue_Click(object? sender, RoutedEventArgs e) =>
        RunFsmAction(sender, order =>
        {
            OrderService.ChangeStatus(order.Id, OrderStatus.Issued);
            ShowMessage($"Заказ {order.OrderRef}: билет выписан.", true);
        });

    private void BtnEntryControl_Click(object? sender, RoutedEventArgs e) =>
        RunFsmAction(sender, order =>
        {
            OrderService.PassEntryControl(order.Id);
            ShowMessage($"Заказ {order.OrderRef}: контроль на входе пройден.", true);
        });

    private async void BtnRefund_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not OrderData order) return;

        // ТЗ: отмена требует причины длиной не менее 10 символов (модальный диалог).
        var dialog = new CancelReasonDialog();
        string? reason = await dialog.ShowDialog<string?>(this);
        if (string.IsNullOrWhiteSpace(reason)) return;

        RunFsmAction(order, () =>
        {
            OrderService.Refund(order.Id, reason);
            ShowMessage($"Заказ {order.OrderRef}: возврат оформлен.", true);
        });
    }

    private void BtnViewDocument_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not OrderData order) return;

        var window = new OrderDetailsWindow();
        window.LoadOrder(order.Id);
        window.ShowDialog(this);
        LoadData();
    }

    private void RunFsmAction(object? sender, Action<OrderData> action)
    {
        if (sender is not Button btn || btn.Tag is not OrderData order) return;
        RunFsmAction(order, () => action(order));
    }

    private void RunFsmAction(OrderData order, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, false);
        }
        finally
        {
            LoadData();
        }
    }

    private void ShowMessage(string message, bool isSuccess)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = isSuccess ? Brushes.LightGreen : Brushes.Red;
        TxtMessage.IsVisible = true;
    }

    // ---------- Переключение панелей ----------

    private void HideAllPanels()
    {
        PanelOrders.IsVisible = false;
        PanelHalls.IsVisible = false;
        PanelStats.IsVisible = false;
        PanelQuotas.IsVisible = false;
        PanelScanner.IsVisible = false;
        PanelLogs.IsVisible = false;
        PanelProfile.IsVisible = false;
    }

    private void ShowOrders_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelOrders.IsVisible = true; }
    private void ShowHalls_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelHalls.IsVisible = true; LoadHalls(); }
    private void ShowStats_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelStats.IsVisible = true; LoadStats(); }
    private void ShowQuotas_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelQuotas.IsVisible = true; LoadQuotaEvents(); }
    private void ShowScanner_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelScanner.IsVisible = true; TxtQrPayload.Focus(); }
    private void ShowLogs_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelLogs.IsVisible = true; LoadLogs(); }
    private void ShowProfile_Click(object? sender, RoutedEventArgs e) { HideAllPanels(); PanelProfile.IsVisible = true; LoadProfile(); }

    // ---------- Залы ----------

    private void BtnRefreshHalls_Click(object? sender, RoutedEventArgs e) => LoadHalls();

    private void LoadHalls()
    {
        try
        {
            Halls.Clear();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                "SELECT id, hall_name, city, parterre_capacity, vip_capacity, base_rent_per_day FROM concert_halls ORDER BY hall_name", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                Halls.Add(new HallInfoData
                {
                    Id = reader.GetInt32("id"),
                    HallName = reader.GetString("hall_name"),
                    City = reader.GetString("city"),
                    ParterreCapacity = reader.GetInt32("parterre_capacity"),
                    VipCapacity = reader.GetInt32("vip_capacity"),
                    RentPerDay = reader.GetDecimal("base_rent_per_day")
                });
            }
        }
        catch (Exception ex) { AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Залы: {ex.Message}", _login); }
    }

    // ---------- Статистика ----------

    private void BtnRefreshStats_Click(object? sender, RoutedEventArgs e) => LoadStats();

    private void LoadStats()
    {
        try
        {
            using var conn = DatabaseHelper.GetConnection();

            StatsByStatus.Clear();
            using (var cmd = new MySqlCommand(
                @"SELECT status, COUNT(*) AS c, COALESCE(SUM(total_amount), 0) AS s
                  FROM ticket_orders GROUP BY status ORDER BY status", conn))
            using (var reader = cmd.ExecuteReader())
                while (reader.Read())
                    StatsByStatus.Add(new StatStatusData
                    {
                        Status = reader.GetString("status"),
                        Count = Convert.ToInt32(reader["c"]),
                        Sum = Convert.ToDecimal(reader["s"])
                    });

            StatsByConcert.Clear();
            using (var cmd = new MySqlCommand(
                @"SELECT e.artist_group_name, e.event_date,
                         COUNT(o.id) AS orders_cnt,
                         COALESCE(SUM(CASE WHEN o.status <> @refund THEN o.total_amount ELSE 0 END), 0) AS revenue,
                         (SELECT COUNT(*) FROM ticket_order_seats s
                            JOIN ticket_orders o2 ON o2.id = s.order_id
                            WHERE o2.event_id = e.id AND o2.status <> @refund) AS tickets
                  FROM concert_events e
                  JOIN ticket_orders o ON o.event_id = e.id
                  GROUP BY e.id, e.artist_group_name, e.event_date
                  ORDER BY revenue DESC", conn))
            {
                cmd.Parameters.AddWithValue("@refund", OrderStatus.Refund);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    StatsByConcert.Add(new StatConcertData
                    {
                        ArtistName = reader.GetString("artist_group_name"),
                        EventDate = reader.GetDateTime("event_date"),
                        OrdersCount = Convert.ToInt32(reader["orders_cnt"]),
                        Revenue = Convert.ToDecimal(reader["revenue"]),
                        Tickets = Convert.ToInt32(reader["tickets"])
                    });
            }

            decimal totalRevenue; int totalTickets; int paidOrders;
            using (var cmd = new MySqlCommand(
                @"SELECT COALESCE(SUM(CASE WHEN status <> @refund THEN total_amount ELSE 0 END), 0) AS rev,
                         SUM(CASE WHEN status <> @refund THEN 1 ELSE 0 END) AS cnt
                  FROM ticket_orders", conn))
            {
                cmd.Parameters.AddWithValue("@refund", OrderStatus.Refund);
                using var reader = cmd.ExecuteReader();
                reader.Read();
                totalRevenue = Convert.ToDecimal(reader["rev"]);
                object cntObj = reader["cnt"];
                paidOrders = cntObj is null or DBNull ? 0 : Convert.ToInt32(cntObj);
            }
            using (var cmd = new MySqlCommand(
                @"SELECT COUNT(*) FROM ticket_order_seats s
                  JOIN ticket_orders o ON o.id = s.order_id
                  WHERE o.status <> @refund", conn))
            {
                cmd.Parameters.AddWithValue("@refund", OrderStatus.Refund);
                totalTickets = Convert.ToInt32(cmd.ExecuteScalar());
            }

            TxtStatRevenue.Text = $"{totalRevenue:N0} ₽";
            TxtStatTickets.Text = totalTickets.ToString();
            TxtStatAvgCheck.Text = paidOrders > 0 ? $"{totalRevenue / paidOrders:N0} ₽" : "0 ₽";
        }
        catch (Exception ex)
        {
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Статистика: {ex.Message}", _login);
            TxtStatRevenue.Text = "ошибка";
        }
    }

    // ---------- Квоты мест ----------

    private void BtnRefreshQuotas_Click(object? sender, RoutedEventArgs e) => LoadQuotaEvents();

    private void LoadQuotaEvents()
    {
        _isUpdatingQuota = true;
        try
        {
            var list = new List<QuotaEventData>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                @"SELECT e.id, e.artist_group_name, e.event_date,
                         h.hall_name, h.parterre_capacity, h.vip_capacity
                  FROM concert_events e
                  JOIN concert_halls h ON h.id = e.hall_id
                  ORDER BY e.event_date", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(new QuotaEventData
                {
                    Id = reader.GetInt32("id"),
                    ArtistName = reader.GetString("artist_group_name"),
                    EventDate = reader.GetDateTime("event_date"),
                    HallName = reader.GetString("hall_name"),
                    ParterreCapacity = reader.GetInt32("parterre_capacity"),
                    VipCapacity = reader.GetInt32("vip_capacity")
                });
            CmbQuotaEvents.ItemsSource = list;
            if (list.Count > 0) CmbQuotaEvents.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"События для квот: {ex.Message}", _login);
            ShowQuotaMessage($"Ошибка загрузки событий: {ex.Message}", false);
        }
        finally
        {
            _isUpdatingQuota = false;
            LoadQuotaSelection();
        }
    }

    private void CmbQuotaEvents_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        => LoadQuotaSelection();

    private int CountSoldSeats(MySqlConnection conn, int eventId, string sector)
    {
        using var cmd = new MySqlCommand(
            @"SELECT COUNT(*) FROM ticket_order_seats s
              JOIN ticket_orders o ON o.id = s.order_id
              WHERE o.event_id = @e AND s.sector_type = @s AND o.status <> @refund", conn);
        cmd.Parameters.AddWithValue("@e", eventId);
        cmd.Parameters.AddWithValue("@s", sector);
        cmd.Parameters.AddWithValue("@refund", OrderStatus.Refund);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private int? GetSavedQuota(MySqlConnection conn, int eventId, string sector)
    {
        using var cmd = new MySqlCommand(
            "SELECT quota FROM event_sector_quotas WHERE event_id = @e AND sector_type = @s", conn);
        cmd.Parameters.AddWithValue("@e", eventId);
        cmd.Parameters.AddWithValue("@s", sector);
        var value = cmd.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToInt32(value);
    }

    private void LoadQuotaSelection()
    {
        if (_isUpdatingQuota) return;
        if (CmbQuotaEvents.SelectedItem is not QuotaEventData ev)
        {
            TxtQuotaHallInfo.Text = "Зал: —";
            TxtQuotaCapacity.Text = "Вместимость зала: —";
            TxtQuotaSold.Text = "Продано: —";
            TxtQuotaFree.Text = "Свободно сейчас: —";
            TxtQuotaParterre.Text = "";
            TxtQuotaVip.Text = "";
            return;
        }
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            int parSold = CountSoldSeats(conn, ev.Id, "Партер");
            int vipSold = CountSoldSeats(conn, ev.Id, "VIP");
            int effPar = GetSavedQuota(conn, ev.Id, "Партер") ?? ev.ParterreCapacity;
            int effVip = GetSavedQuota(conn, ev.Id, "VIP") ?? ev.VipCapacity;

            TxtQuotaHallInfo.Text = $"Зал: {ev.HallName}";
            TxtQuotaCapacity.Text = $"Вместимость зала: партер {ev.ParterreCapacity}, VIP {ev.VipCapacity}";
            TxtQuotaSold.Text = $"Продано (без возвратов): партер {parSold}, VIP {vipSold}";
            TxtQuotaParterre.Text = effPar.ToString();
            TxtQuotaVip.Text = effVip.ToString();
            TxtQuotaFree.Text = $"Свободно сейчас: партер {Math.Max(0, effPar - parSold)}, VIP {Math.Max(0, effVip - vipSold)}";
        }
        catch (Exception ex)
        {
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Квоты (выбор события): {ex.Message}", _login);
            ShowQuotaMessage($"Ошибка загрузки квот: {ex.Message}", false);
        }
    }

    private void ShowQuotaMessage(string text, bool ok)
    {
        TxtQuotaMessage.Text = text;
        TxtQuotaMessage.Foreground = ok ? Brushes.LightGreen : Brushes.Red;
        TxtQuotaMessage.IsVisible = true;
    }

    private void BtnSaveQuotas_Click(object? sender, RoutedEventArgs e)
    {
        if (CmbQuotaEvents.SelectedItem is not QuotaEventData ev) return;
        if (!int.TryParse(TxtQuotaParterre.Text?.Trim(), out int pq) || pq < 0)
        { ShowQuotaMessage("Партер: введите неотрицательное целое число.", false); return; }
        if (!int.TryParse(TxtQuotaVip.Text?.Trim(), out int vq) || vq < 0)
        { ShowQuotaMessage("VIP: введите неотрицательное целое число.", false); return; }
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            foreach (var (sector, quota) in new (string, int)[] { ("Партер", pq), ("VIP", vq) })
            {
                using var cmd = new MySqlCommand(
                    @"INSERT INTO event_sector_quotas (event_id, sector_type, quota)
                      VALUES (@e, @s, @q)
                      ON DUPLICATE KEY UPDATE quota = @q", conn);
                cmd.Parameters.AddWithValue("@e", ev.Id);
                cmd.Parameters.AddWithValue("@s", sector);
                cmd.Parameters.AddWithValue("@q", quota);
                cmd.ExecuteNonQuery();
            }
            ShowQuotaMessage($"Квоты сохранены: партер {pq}, VIP {vq}.", true);
            AppLogger.Log(AppLogger.Info, "ManagerDashboard",
                $"Квоты обновлены для «{ev.DisplayTitle}»: партер {pq}, VIP {vq}", _login);
            LoadQuotaSelection();
        }
        catch (Exception ex)
        {
            ShowQuotaMessage($"Ошибка сохранения квот: {ex.Message}", false);
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Квоты (сохранение): {ex.Message}", _login);
        }
    }

    private void BtnResetQuotas_Click(object? sender, RoutedEventArgs e)
    {
        if (CmbQuotaEvents.SelectedItem is not QuotaEventData ev) return;
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand("DELETE FROM event_sector_quotas WHERE event_id = @e", conn);
            cmd.Parameters.AddWithValue("@e", ev.Id);
            cmd.ExecuteNonQuery();
            ShowQuotaMessage("Квоты сброшены — действует вместимость зала.", true);
            AppLogger.Log(AppLogger.Info, "ManagerDashboard",
                $"Квоты сброшены для «{ev.DisplayTitle}»", _login);
            LoadQuotaSelection();
        }
        catch (Exception ex)
        {
            ShowQuotaMessage($"Ошибка сброса квот: {ex.Message}", false);
        }
    }

    // ---------- Контроль на входе (сканирование QR) ----------

    private void TxtQrPayload_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ScanQr();
    }

    private void BtnScanQr_Click(object? sender, RoutedEventArgs e) => ScanQr();

    private void ShowScanResult(string text, string colorHex, string? details)
    {
        TxtScanResult.Text = text;
        TxtScanResult.Foreground = new SolidColorBrush(Color.Parse(colorHex));
        TxtScanResult.IsVisible = true;
        TxtScanDetails.Text = details ?? "";
        TxtScanDetails.IsVisible = !string.IsNullOrWhiteSpace(details);
    }

    private void ScanQr()
    {
        string payload = TxtQrPayload?.Text?.Trim() ?? "";
        if (payload.Length == 0)
        {
            ShowScanResult("Введите или отсканируйте QR-код билета.", "#FF6B6B", null);
            return;
        }

        string[] parts = payload.Split('|');
        if (parts.Length != 6 || parts[0] != "PR23-KTZ")
        {
            ShowScanResult("Некорректный формат QR-кода.", "#FF6B6B",
                "Ожидается: PR23-KTZ|номер|покупатель|концерт|дата|подпись");
            AppLogger.Log(AppLogger.Warn, "ManagerDashboard", "QR: некорректный формат отклонён", _login);
            return;
        }

        string orderRef = parts[1];
        string signature = parts[5];
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                @"SELECT o.id, o.order_datetime, o.status, o.total_amount,
                         b.full_name AS buyer, e.artist_group_name,
                         (SELECT COUNT(*) FROM ticket_order_seats s WHERE s.order_id = o.id) AS seats
                  FROM ticket_orders o
                  JOIN ticket_buyers b ON b.id = o.buyer_id
                  JOIN concert_events e ON e.id = o.event_id
                  WHERE o.order_reference = @ref", conn);
            cmd.Parameters.AddWithValue("@ref", orderRef);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
            {
                ShowScanResult("Билет не найден в базе данных.", "#FF6B6B", $"Номер: {orderRef}");
                AppLogger.Log(AppLogger.Warn, "ManagerDashboard", $"QR: билет {orderRef} не найден", _login);
                return;
            }
            long orderId = reader.GetInt64("id");
            DateTime orderDate = reader.GetDateTime("order_datetime");
            string status = reader.GetString("status");
            decimal total = reader.GetDecimal("total_amount");
            string buyer = reader.GetString("buyer");
            string artist = reader.GetString("artist_group_name");
            int seats = reader.GetInt32("seats");
            reader.Close();

            if (!TicketSignature.Verify(orderRef, orderDate, buyer, total, seats, signature))
            {
                ShowScanResult("НЕДЕЙСТВИТЕЛЬНЫЙ БИЛЕТ", "#FF6B6B",
                    "Цифровая подпись SHA256 не совпадает — билет подделан или повреждён.");
                AppLogger.Log(AppLogger.Warn, "ManagerDashboard",
                    $"QR: неверная подпись по билету {orderRef}", _login);
                return;
            }

            switch (status)
            {
                case OrderStatus.EntryPassed:
                    ShowScanResult("Билет уже использован", "#FFD700",
                        $"Контроль на входе ранее пройден. {artist} — {buyer}");
                    AppLogger.Log(AppLogger.Info, "ManagerDashboard",
                        $"QR: повторное предъявление {orderRef}", _login);
                    break;
                case OrderStatus.Refund:
                    ShowScanResult("ПРОХОД ЗАПРЕЩЁН", "#FF6B6B",
                        $"Билет возвращён покупателем. {artist} — {buyer}");
                    AppLogger.Log(AppLogger.Warn, "ManagerDashboard",
                        $"QR: возвратный билет {orderRef} предъявлен на входе", _login);
                    break;
                case OrderStatus.Issued:
                    try
                    {
                        OrderService.PassEntryControl(orderId);
                    }
                    catch (Exception ex)
                    {
                        ShowScanResult("Ошибка при отметке прохода", "#FF6B6B", ex.Message);
                        AppLogger.Log(AppLogger.Error, "ManagerDashboard",
                            $"QR: PassEntryControl {orderRef}: {ex.Message}", _login);
                        return;
                    }
                    ShowScanResult("ПРОХОД РАЗРЕШЁН", "#2BEE8C",
                        $"{artist} — {buyer}. Билет {orderRef}, мест: {seats}, сумма: {total:0.00} ₽. Контроль на входе отмечен.");
                    AppLogger.Log(AppLogger.Info, "ManagerDashboard",
                        $"Контроль на входе пройден по билету {orderRef}", _login);
                    if (TxtQrPayload is not null) TxtQrPayload.Text = "";
                    LoadData();
                    break;
                default:
                    ShowScanResult("Билет не выписан", "#FFD700",
                        $"Статус «{status}». Проход возможен только по выписанному билету.");
                    AppLogger.Log(AppLogger.Warn, "ManagerDashboard",
                        $"QR: билет {orderRef} в статусе «{status}»", _login);
                    break;
            }
        }
        catch (Exception ex)
        {
            ShowScanResult("Ошибка проверки билета", "#FF6B6B", ex.Message);
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"QR {orderRef}: {ex.Message}", _login);
        }
    }

    // ---------- Логи ----------

    private bool ApplyLogFilter(object item)
    {
        if (item is not LogEntryData entry) return false;

        if (CmbLogLevel?.SelectedItem is string level && level != "Все" &&
            !string.Equals(entry.Level, level, StringComparison.OrdinalIgnoreCase))
            return false;

        if (CmbLogSource?.SelectedItem is string sourceItem && sourceItem != "Все источники" &&
            !string.Equals(entry.Source, sourceItem, StringComparison.OrdinalIgnoreCase))
            return false;

        string search = TxtLogSearch?.Text?.Trim() ?? "";
        if (search.Length > 0)
        {
            bool matches =
                entry.Message.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                entry.Source.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                entry.Actor.Contains(search, StringComparison.OrdinalIgnoreCase);
            if (!matches) return false;
        }
        return true;
    }

    private void CmbLogLevel_SelectionChanged(object? sender, SelectionChangedEventArgs e) => _logsView?.Refresh();
    private void TxtLogSearch_TextChanged(object? sender, TextChangedEventArgs e) => _logsView?.Refresh();

    private void BtnRefreshLogs_Click(object? sender, RoutedEventArgs e) => LoadLogs();

    private void LoadLogs()
    {
        try
        {
            Logs.Clear();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                @"SELECT id, created_at, level, source, message, COALESCE(actor, '—') AS actor
                  FROM app_logs
                  ORDER BY created_at DESC, id DESC
                  LIMIT 200", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                Logs.Add(new LogEntryData
                {
                    Id = reader.GetInt64("id"),
                    CreatedAt = reader.GetDateTime("created_at"),
                    Level = reader.GetString("level"),
                    Source = reader.GetString("source"),
                    Message = reader.GetString("message"),
                    Actor = reader.GetString("actor")
                });
            _logsView.Refresh();
        }
        catch (Exception ex)
        {
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Логи: {ex.Message}", _login);
        }
    }

    // ---------- Профиль ----------

    private void LoadProfile()
    {
        string login = _login ?? "";
        try
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = new MySqlCommand(
                @"SELECT u.full_name, u.login, r.name AS role
                  FROM users u JOIN roles r ON r.id = u.role_id
                  WHERE u.login = @l", conn);
            cmd.Parameters.AddWithValue("@l", login);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                TxtProfileFullName.Text = reader.GetString("full_name");
                TxtProfileLogin.Text = reader.GetString("login");
                TxtProfileRole.Text = reader.GetString("role");
                return;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log(AppLogger.Error, "ManagerDashboard", $"Профиль: {ex.Message}", _login);
        }
        TxtProfileFullName.Text = _name;
        TxtProfileLogin.Text = string.IsNullOrWhiteSpace(login) ? "—" : login;
        TxtProfileRole.Text = "Менеджер билетной программы";
    }

    private void BtnLogout_Click(object? sender, RoutedEventArgs e) { new MainWindow().Show(); this.Close(); }
}

using System;
using System.Collections.Generic;
using Avalon.Core;
using Microsoft.Data.Sqlite;

namespace Avalon.Services;






public static class OrderService
{
    
    public const int SeatsPerRow = 20;

    
    
    
    
    
    public static long CreateBooking(
        int buyerId, int eventId,
        int parterreQty, int vipQty,
        decimal parterrePrice, decimal vipPrice,
        bool hasPromoSubscription,
        int parterreCapacity, int vipCapacity,
        int? staffUserId = null)
    {
        var totals = OrderCalculator.Calculate(
            parterreQty, vipQty, parterrePrice, vipPrice, hasPromoSubscription);

        using var conn = DatabaseHelper.GetConnection();
        using var tx = conn.BeginTransaction();

        
        int effectiveParterre = parterreCapacity, effectiveVip = vipCapacity;
        using (var qcmd = new SqliteCommand(
            "SELECT sector_type, quota FROM event_sector_quotas WHERE event_id = @e", conn, tx))
        {
            qcmd.Parameters.AddWithValue("@e", eventId);
            using var reader = qcmd.ExecuteReader();
            while (reader.Read())
            {
                if (reader.GetString("sector_type") == "Партер") effectiveParterre = reader.GetInt32("quota");
                else if (reader.GetString("sector_type") == "VIP") effectiveVip = reader.GetInt32("quota");
            }
        }

        
        int soldParterre = CountSoldSeats(conn, tx, eventId, "Партер");
        int soldVip = CountSoldSeats(conn, tx, eventId, "VIP");

        if (soldParterre + parterreQty > effectiveParterre)
            throw new InvalidOperationException(
                $"Не хватает мест в партере: свободно {Math.Max(0, effectiveParterre - soldParterre)}, запрошено {parterreQty}.");

        if (soldVip + vipQty > effectiveVip)
            throw new InvalidOperationException(
                $"Не хватает мест в VIP: свободно {Math.Max(0, effectiveVip - soldVip)}, запрошено {vipQty}.");

        string orderRef = GenerateNextReference(conn, tx);

        long orderId;
        
        
        
        
        int? authorId = staffUserId ?? ResolveOnlineAuthorId(conn, tx);
        string insertSql = authorId.HasValue
            ? @"INSERT INTO ticket_orders
                (order_reference, user_id, buyer_id, event_id, order_datetime, service_fee, total_amount, status)
              VALUES (@ref, @user, @buyer, @event, @date, @fee, @total, @status)"
            : @"INSERT INTO ticket_orders
                (order_reference, buyer_id, event_id, order_datetime, service_fee, total_amount, status)
              VALUES (@ref, @buyer, @event, @date, @fee, @total, @status)";
        try
        {
            using var cmd = new SqliteCommand(insertSql, conn, tx);
            cmd.Parameters.AddWithValue("@ref", orderRef);
            if (authorId.HasValue)
                cmd.Parameters.AddWithValue("@user", authorId.Value);
            cmd.Parameters.AddWithValue("@buyer", buyerId);
            cmd.Parameters.AddWithValue("@event", eventId);
            cmd.Parameters.AddWithValue("@date", DateTime.Now);
            cmd.Parameters.AddWithValue("@fee", totals.ServiceFee);
            cmd.Parameters.AddWithValue("@total", totals.Total);
            cmd.Parameters.AddWithValue("@status", OrderStatus.Booking);
            cmd.ExecuteNonQuery();
            using var idCmd = new SqliteCommand("SELECT last_insert_rowid();", conn, tx);
            orderId = Convert.ToInt64(idCmd.ExecuteScalar());
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19 &&
                                        ex.Message.IndexOf("user_id", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            throw new InvalidOperationException(
                "Онлайн-канал не настроен: не найден технический аккаунт роли «Клиент». " +
                "Локальная база создаётся автоматически при первом запуске — удалите файл " +
                "concert_agency.db рядом с исполняемым файлом приложения и запустите его снова.", ex);
        }

        InsertSeats(conn, tx, orderId, "Партер", parterreQty, totals.ParterreFinalPrice, soldParterre);
        InsertSeats(conn, tx, orderId, "VIP", vipQty, totals.VipFinalPrice, soldVip);

        tx.Commit();
        return orderId;
    }

    
    public static void ChangeStatus(long orderId, string targetStatus, string? cancelReason = null)
    {
        using var conn = DatabaseHelper.GetConnection();

        string currentStatus;
        DateTime eventDate;
        string orderRef = $"#{orderId}";
        using (var cmd = new SqliteCommand(
            @"SELECT o.status, e.event_date, o.order_reference
              FROM ticket_orders o JOIN concert_events e ON e.id = o.event_id
              WHERE o.id = @id", conn))
        {
            cmd.Parameters.AddWithValue("@id", orderId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                throw new InvalidOperationException($"Заказ #{orderId} не найден.");
            currentStatus = reader.GetString("status");
            eventDate = reader.GetDateTime("event_date");
            orderRef = reader.GetString("order_reference");
        }

        
        OrderStateMachine.Transition(currentStatus, targetStatus, eventDate, DateTime.Now);

        
        if (targetStatus == OrderStatus.Paid)
        {
            using var countCmd = new SqliteCommand(
                "SELECT COUNT(*) FROM ticket_order_seats WHERE order_id = @id", conn);
            countCmd.Parameters.AddWithValue("@id", orderId);
            if (Convert.ToInt32(countCmd.ExecuteScalar()) == 0)
                throw new InvalidOperationException(
                    "Нельзя перевести пустой заказ в статус «Оплачен»: в документе нет позиций.");
        }

        using var upd = new SqliteCommand(
            "UPDATE ticket_orders SET status = @status, cancel_reason = @reason WHERE id = @id", conn);
        upd.Parameters.AddWithValue("@status", targetStatus);
        upd.Parameters.AddWithValue("@reason", (object?)cancelReason ?? DBNull.Value);
        upd.Parameters.AddWithValue("@id", orderId);
        upd.ExecuteNonQuery();
    }

    
    public static void PayAndIssue(long orderId)
    {
        ChangeStatus(orderId, OrderStatus.Paid);
        ChangeStatus(orderId, OrderStatus.Issued);
    }

    
    public static void Refund(long orderId, string reason) =>
        ChangeStatus(orderId, OrderStatus.Refund, reason);

    
    public static void PassEntryControl(long orderId) =>
        ChangeStatus(orderId, OrderStatus.EntryPassed);

    
    public static void ExpireBooking(long orderId) =>
        ChangeStatus(orderId, OrderStatus.Refund, "Бронь истекла (15 мин)");


    

    
    public sealed class OrderHeaderInfo
    {
        public long OrderId { get; init; }
        public string OrderRef { get; init; } = "";
        public DateTime OrderDate { get; init; }
        public string Status { get; init; } = "";
        public string? CancelReason { get; init; }
        public decimal ServiceFee { get; init; }
        public decimal TotalAmount { get; init; }
        public string BuyerName { get; init; } = "";
        public string ArtistName { get; init; } = "";
        public DateTime EventDate { get; init; }
        public string? ResponsibleName { get; init; }
    }

    
    public sealed class OrderSeatLine
    {
        public long SeatId { get; init; }
        public string SectorType { get; init; } = "";
        public int RowNum { get; init; }
        public int SeatNum { get; init; }
        public decimal BaseSeatPrice { get; init; }
        public decimal FinalSeatCost { get; init; }
    }

    
    public static OrderHeaderInfo LoadHeader(long orderId)
    {
        using var conn = DatabaseHelper.GetConnection();
        return LoadHeader(conn, null, orderId);
    }

    private static OrderHeaderInfo LoadHeader(SqliteConnection conn, SqliteTransaction? tx, long orderId)
    {
        const string sql =
            @"SELECT o.order_reference, o.order_datetime, o.status, o.cancel_reason,
                     o.service_fee, o.total_amount,
                     b.full_name AS buyer_name, e.artist_group_name, e.event_date,
                     u.full_name AS responsible_name
              FROM ticket_orders o
              JOIN ticket_buyers b ON b.id = o.buyer_id
              JOIN concert_events e ON e.id = o.event_id
              LEFT JOIN users u ON u.id = o.user_id
              WHERE o.id = @id";
        using var cmd = tx is null ? new SqliteCommand(sql, conn) : new SqliteCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@id", orderId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            throw new InvalidOperationException($"Заказ #{orderId} не найден.");

        return new OrderHeaderInfo
        {
            OrderId = orderId,
            OrderRef = reader.GetString("order_reference"),
            OrderDate = reader.GetDateTime("order_datetime"),
            Status = reader.GetString("status"),
            CancelReason = reader.IsDBNull(reader.GetOrdinal("cancel_reason")) ? null : reader.GetString("cancel_reason"),
            ServiceFee = reader.GetDecimal("service_fee"),
            TotalAmount = reader.GetDecimal("total_amount"),
            BuyerName = reader.GetString("buyer_name"),
            ArtistName = reader.GetString("artist_group_name"),
            EventDate = reader.GetDateTime("event_date"),
            ResponsibleName = reader.IsDBNull(reader.GetOrdinal("responsible_name")) ? null : reader.GetString("responsible_name"),
        };
    }

    
    public static List<OrderSeatLine> LoadSeats(long orderId)
    {
        using var conn = DatabaseHelper.GetConnection();
        using var cmd = new SqliteCommand(
            @"SELECT id, sector_type, row_num, seat_num, base_seat_price, final_seat_cost
              FROM ticket_order_seats
              WHERE order_id = @id
              ORDER BY sector_type, row_num, seat_num", conn);
        cmd.Parameters.AddWithValue("@id", orderId);

        var lines = new List<OrderSeatLine>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            lines.Add(new OrderSeatLine
            {
                SeatId = Convert.ToInt64(reader["id"]),
                SectorType = reader.GetString("sector_type"),
                RowNum = reader.GetInt32("row_num"),
                SeatNum = reader.GetInt32("seat_num"),
                BaseSeatPrice = reader.GetDecimal("base_seat_price"),
                FinalSeatCost = reader.GetDecimal("final_seat_cost"),
            });
        }
        return lines;
    }

    
    public static void AddSeat(long orderId, string sector)
    {
        if (sector != "Партер" && sector != "VIP")
            throw new ArgumentException("Сектор должен быть «Партер» или «VIP».", nameof(sector));

        using var conn = DatabaseHelper.GetConnection();
        using var tx = conn.BeginTransaction();

        var header = LoadHeader(conn, tx, orderId);
        EnsureBooking(header.Status);

        
        decimal parterrePrice, vipPrice; int parterreCapacity, vipCapacity; int eventId;
        using (var cmd = new SqliteCommand(
            @"SELECT e.id, e.parterre_price, e.vip_price,
                     COALESCE((SELECT q.quota FROM event_sector_quotas q
                                WHERE q.event_id = e.id AND q.sector_type = 'Партер'),
                              COALESCE(h.parterre_capacity, 0)) AS parterre_capacity,
                     COALESCE((SELECT q.quota FROM event_sector_quotas q
                                WHERE q.event_id = e.id AND q.sector_type = 'VIP'),
                              COALESCE(h.vip_capacity, 0)) AS vip_capacity
              FROM ticket_orders o
              JOIN concert_events e ON e.id = o.event_id
              JOIN concert_halls h ON h.id = e.hall_id
              WHERE o.id = @id", conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", orderId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                throw new InvalidOperationException($"Заказ #{orderId} не найден.");
            eventId = reader.GetInt32("id");
            parterrePrice = reader.GetDecimal("parterre_price");
            vipPrice = reader.GetDecimal("vip_price");
            parterreCapacity = reader.GetInt32("parterre_capacity");
            vipCapacity = reader.GetInt32("vip_capacity");
        }

        int alreadySold = CountSoldSeats(conn, tx, eventId, sector);
        int capacity = sector == "VIP" ? vipCapacity : parterreCapacity;
        if (alreadySold + 1 > capacity)
            throw new InvalidOperationException(
                $"Не хватает мест в секторе «{sector}»: свободно {Math.Max(0, capacity - alreadySold)}.");

        decimal basePrice = sector == "VIP" ? vipPrice : parterrePrice;
        decimal finalPrice = OrderCalculator.FinalSeatCost(sector, basePrice);
        int seatNumber = alreadySold + 1;
        int rowNumber = (seatNumber - 1) / SeatsPerRow + 1;

        using (var cmd = new SqliteCommand(
            @"INSERT INTO ticket_order_seats
                (order_id, sector_type, row_num, seat_num, base_seat_price, final_seat_cost)
              VALUES (@oid, @sector, @row, @seat, @base, @final)", conn, tx))
        {
            cmd.Parameters.AddWithValue("@oid", orderId);
            cmd.Parameters.AddWithValue("@sector", sector);
            cmd.Parameters.AddWithValue("@row", rowNumber);
            cmd.Parameters.AddWithValue("@seat", seatNumber);
            cmd.Parameters.AddWithValue("@base", basePrice);
            cmd.Parameters.AddWithValue("@final", finalPrice);
            cmd.ExecuteNonQuery();
        }

        RecomputeTotals(conn, tx, orderId);
        tx.Commit();
    }

    
    
    public static long RemoveSeat(long seatId)
    {
        using var conn = DatabaseHelper.GetConnection();
        using var tx = conn.BeginTransaction();

        long orderId;
        string status;
        using (var cmd = new SqliteCommand(
            @"SELECT s.order_id, o.status
              FROM ticket_order_seats s JOIN ticket_orders o ON o.id = s.order_id
              WHERE s.id = @id", conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", seatId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                throw new InvalidOperationException("Позиция не найдена.");
            orderId = Convert.ToInt64(reader["order_id"]);
            status = reader.GetString("status");
        }

        EnsureBooking(status);

        using (var cmd = new SqliteCommand(
            "DELETE FROM ticket_order_seats WHERE id = @id", conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", seatId);
            cmd.ExecuteNonQuery();
        }

        RecomputeTotals(conn, tx, orderId);
        tx.Commit();
        return orderId;
    }

    private static void EnsureBooking(string status)
    {
        if (!string.Equals(status, OrderStatus.Booking, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Редактирование позиций разрешено только в статусе «{OrderStatus.Booking}». " +
                $"Оплаченные и закрытые документы изменению не подлежат (текущий статус: «{status}»).");
    }

    
    private static void RecomputeTotals(SqliteConnection conn, SqliteTransaction tx, long orderId)
    {
        decimal seatsTotal;
        using (var cmd = new SqliteCommand(
            @"SELECT COALESCE(SUM(final_seat_cost), 0) FROM ticket_order_seats WHERE order_id = @id",
            conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", orderId);
            seatsTotal = Convert.ToDecimal(cmd.ExecuteScalar());
        }

        bool hasPromo = false;
        using (var cmd = new SqliteCommand(
            @"SELECT COALESCE(b.has_promo_subscription, 0)
              FROM ticket_orders o LEFT JOIN ticket_buyers b ON b.id = o.buyer_id
              WHERE o.id = @id", conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", orderId);
            hasPromo = Convert.ToBoolean(cmd.ExecuteScalar());
        }

        decimal fee = hasPromo
            ? 0m
            : Math.Round(seatsTotal * OrderCalculator.ServiceFeeRate, 2, MidpointRounding.AwayFromZero);

        using var upd = new SqliteCommand(
            "UPDATE ticket_orders SET service_fee = @fee, total_amount = @total WHERE id = @id",
            conn, tx);
        upd.Parameters.AddWithValue("@fee", fee);
        upd.Parameters.AddWithValue("@total", seatsTotal + fee);
        upd.Parameters.AddWithValue("@id", orderId);
        upd.ExecuteNonQuery();
    }

    
    private static int? ResolveOnlineAuthorId(SqliteConnection conn, SqliteTransaction tx)
    {
        using var cmd = new SqliteCommand(
            @"SELECT u.id FROM users u JOIN roles r ON r.id = u.role_id
              WHERE r.name = 'Клиент' ORDER BY u.id LIMIT 1", conn, tx);
        var value = cmd.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToInt32(value);
    }

    

    private static int CountSoldSeats(SqliteConnection conn, SqliteTransaction tx, int eventId, string sector)
    {
        using var cmd = new SqliteCommand(
            @"SELECT COUNT(*) FROM ticket_order_seats s
              JOIN ticket_orders o ON o.id = s.order_id
              WHERE o.event_id = @event AND s.sector_type = @sector
                AND o.status <> @refund", conn, tx);
        cmd.Parameters.AddWithValue("@event", eventId);
        cmd.Parameters.AddWithValue("@sector", sector);
        cmd.Parameters.AddWithValue("@refund", OrderStatus.Refund);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void InsertSeats(
        SqliteConnection conn, SqliteTransaction tx,
        long orderId, string sector, int qty, decimal finalPrice, int alreadySold)
    {
        for (int i = 0; i < qty; i++)
        {
            int seatNumber = alreadySold + i + 1;
            int rowNumber = (seatNumber - 1) / SeatsPerRow + 1;

            using var cmd = new SqliteCommand(
                @"INSERT INTO ticket_order_seats
                    (order_id, sector_type, row_num, seat_num, base_seat_price, final_seat_cost)
                  VALUES (@oid, @sector, @row, @seat, @base, @final)", conn, tx);
            cmd.Parameters.AddWithValue("@oid", orderId);
            cmd.Parameters.AddWithValue("@sector", sector);
            cmd.Parameters.AddWithValue("@row", rowNumber);
            cmd.Parameters.AddWithValue("@seat", seatNumber);
            
            cmd.Parameters.AddWithValue("@base", sector == "VIP" ? finalPrice - OrderCalculator.VipBadgeSurcharge : finalPrice);
            cmd.Parameters.AddWithValue("@final", finalPrice);
            cmd.ExecuteNonQuery();
        }
    }

    
    public static string GenerateNextReference(SqliteConnection conn, SqliteTransaction? tx = null)
    {
        int year = DateTime.Now.Year;
        int maxSeq = 0;

        using var cmd = new SqliteCommand(
            "SELECT order_reference FROM ticket_orders WHERE order_reference LIKE @mask", conn, tx);
        cmd.Parameters.AddWithValue("@mask", $"PR23-KTZ-{year}-%");

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string? refValue = reader.IsDBNull(0) ? null : reader.GetString(0);
            if (DocumentNumber.TryParse(refValue, out int refYear, out int seq) && refYear == year)
                maxSeq = Math.Max(maxSeq, seq);
        }

        return DocumentNumber.Format(year, DocumentNumber.NextSequence(maxSeq));
    }
}

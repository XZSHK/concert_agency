using System;
using System.Collections.Generic;

namespace Avalon.Core;
















public static class OrderStateMachine
{
    private static readonly Dictionary<string, HashSet<string>> Allowed = new()
    {
        [OrderStatus.Booking] = new() { OrderStatus.Paid, OrderStatus.Refund },
        [OrderStatus.Paid] = new() { OrderStatus.Issued, OrderStatus.Refund },
        [OrderStatus.Issued] = new() { OrderStatus.EntryPassed, OrderStatus.Refund },
        [OrderStatus.EntryPassed] = new(),
        [OrderStatus.Refund] = new(),
    };

    
    public static bool CanTransition(string from, string to)
    {
        if (!OrderStatus.IsValid(from) || !OrderStatus.IsValid(to)) return false;
        return Allowed.TryGetValue(from, out var next) && next.Contains(to);
    }

    
    public static IReadOnlyCollection<string> GetNextStatuses(string from)
    {
        if (!OrderStatus.IsValid(from)) return Array.Empty<string>();
        return Allowed[from];
    }

    
    
    
    
    
    public static bool CanRefund(string from, DateTime eventDate, DateTime now)
    {
        if (!CanTransition(from, OrderStatus.Refund)) return false;
        if (from == OrderStatus.Booking) return true; 
        return eventDate - now >= TimeSpan.FromHours(24);
    }

    
    
    
    
    
    
    
    
    
    
    public static string Transition(
        string currentStatus, string targetStatus,
        DateTime eventDate, DateTime now)
    {
        if (!OrderStatus.IsValid(currentStatus))
            throw new InvalidOperationException($"Неизвестный текущий статус заказа: '{currentStatus}'.");

        if (!OrderStatus.IsValid(targetStatus))
            throw new InvalidOperationException($"Неизвестный целевой статус заказа: '{targetStatus}'.");

        if (OrderStatus.IsClosed(currentStatus))
            throw new InvalidOperationException(
                $"Документ закрыт (статус '{currentStatus}'). Редактирование и переходы запрещены.");

        if (!CanTransition(currentStatus, targetStatus))
            throw new InvalidOperationException(
                $"Недопустимый переход FSM: '{currentStatus}' -> '{targetStatus}'.");

        if (targetStatus == OrderStatus.Refund && currentStatus != OrderStatus.Booking)
        {
            
            
            TimeSpan untilEvent = eventDate - now;
            if (untilEvent < TimeSpan.FromHours(24))
                throw new InvalidOperationException(
                    "Возврат билетов заблокирован: до даты проведения концерта осталось менее 24 часов.");
        }

        return targetStatus;
    }

    
    
    
    
    public static void EnsureEditable(string status)
    {
        if (!OrderStatus.IsValid(status))
            throw new InvalidOperationException($"Неизвестный статус заказа: '{status}'.");

        if (OrderStatus.IsClosed(status))
            throw new InvalidOperationException(
                $"Документ закрыт (статус '{status}'). Редактирование запрещено.");
    }
}

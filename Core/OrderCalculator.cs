using System;

namespace Avalon.Core;









public static class OrderCalculator
{
    
    public const decimal VipBadgeSurcharge = 500m;

    
    public const decimal ServiceFeeRate = 0.10m;

    
    public static decimal FinalSeatCost(string sectorType, decimal baseSeatPrice)
    {
        if (baseSeatPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(baseSeatPrice), "Цена места не может быть отрицательной.");

        return IsVip(sectorType) ? baseSeatPrice + VipBadgeSurcharge : baseSeatPrice;
    }

    public static bool IsVip(string sectorType) =>
        string.Equals(sectorType?.Trim(), "VIP", StringComparison.OrdinalIgnoreCase);

    
    
    
    
    
    
    
    
    public static OrderTotals Calculate(
        int parterreQty, int vipQty,
        decimal parterrePrice, decimal vipPrice,
        bool hasPromoSubscription)
    {
        if (parterreQty < 0) throw new ArgumentOutOfRangeException(nameof(parterreQty));
        if (vipQty < 0) throw new ArgumentOutOfRangeException(nameof(vipQty));
        if (parterreQty + vipQty == 0)
            throw new ArgumentException("Выберите хотя бы один билет.");

        decimal parterreFinal = FinalSeatCost("Партер", parterrePrice);
        decimal vipFinal = FinalSeatCost("VIP", vipPrice);

        decimal subtotal = parterreQty * parterreFinal + vipQty * vipFinal;
        decimal serviceFee = hasPromoSubscription
            ? 0m
            : Math.Round(subtotal * ServiceFeeRate, 2, MidpointRounding.AwayFromZero);
        decimal total = subtotal + serviceFee;

        return new OrderTotals(
            ParterreFinalPrice: parterreFinal,
            VipFinalPrice: vipFinal,
            Subtotal: subtotal,
            ServiceFee: serviceFee,
            Total: total,
            SeatsCount: parterreQty + vipQty);
    }

    
    
    
    
    public static decimal CalculateProducerFee(decimal potentialRevenue) =>
        Math.Round(potentialRevenue * 0.30m, 2, MidpointRounding.AwayFromZero);

    public static decimal PotentialRevenue(
        decimal parterrePrice, int parterreCapacity,
        decimal vipPrice, int vipCapacity) =>
        parterrePrice * parterreCapacity + vipPrice * vipCapacity;
}


public sealed record OrderTotals(
    decimal ParterreFinalPrice,
    decimal VipFinalPrice,
    decimal Subtotal,
    decimal ServiceFee,
    decimal Total,
    int SeatsCount);

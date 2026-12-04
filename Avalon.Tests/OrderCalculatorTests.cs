using Avalon.Core;
using Xunit;

namespace Avalon.Tests;







public class OrderCalculatorTests
{
    [Fact]
    public void Test1_StandardOrderCalculation()
    {
        var totals = OrderCalculator.Calculate(
            parterreQty: 2, vipQty: 1,
            parterrePrice: 1500m, vipPrice: 3000m,
            hasPromoSubscription: false);

        Assert.Equal(1500m, totals.ParterreFinalPrice);
        Assert.Equal(3500m, totals.VipFinalPrice); 
        Assert.Equal(6500m, totals.Subtotal);      
        Assert.Equal(650m, totals.ServiceFee);     
        Assert.Equal(7150m, totals.Total);
        Assert.Equal(3, totals.SeatsCount);
    }

    [Fact]
    public void Test1_SingleParterreSeat()
    {
        var totals = OrderCalculator.Calculate(1, 0, 2000m, 4000m, false);

        Assert.Equal(2000m, totals.Subtotal);
        Assert.Equal(200m, totals.ServiceFee);
        Assert.Equal(2200m, totals.Total);
    }

    
    
    
    
    
    [Fact]
    public void Test2_PromoSubscriptionZeroesServiceFee()
    {
        var totals = OrderCalculator.Calculate(
            parterreQty: 2, vipQty: 1,
            parterrePrice: 1500m, vipPrice: 3000m,
            hasPromoSubscription: true);

        Assert.Equal(6500m, totals.Subtotal);
        Assert.Equal(0m, totals.ServiceFee); 
        Assert.Equal(6500m, totals.Total);
    }

    [Fact]
    public void Test2_VipBadgeSurcharge()
    {
        Assert.Equal(3500m, OrderCalculator.FinalSeatCost("VIP", 3000m));
        Assert.Equal(1500m, OrderCalculator.FinalSeatCost("Партер", 1500m));
        Assert.Equal(3500m, OrderCalculator.FinalSeatCost("vip", 3000m)); 
    }

    [Fact]
    public void Test2_ProducerFeeIs30PercentOfPotential()
    {
        decimal potential = OrderCalculator.PotentialRevenue(1500m, 800, 3000m, 100);
        Assert.Equal(1_500_000m, potential); 
        Assert.Equal(450_000m, OrderCalculator.CalculateProducerFee(potential));
    }
}

using System;
using UniStayDesktop.Models;

namespace UniStayDesktop.Services;

/// <summary>
/// Centralized billing rules for electricity (Fixed vs EVN 6-tier) and water/service charges.
/// </summary>
public static class BillingCalculator
{
    private static readonly (int CapKwh, decimal RateVnd)[] EvnTiers =
    {
        (50, 1893m),
        (50, 1956m),
        (100, 2271m),
        (100, 2860m),
        (100, 3197m),
        (int.MaxValue, 3302m)
    };

    public static decimal CalculateElectricAmount(int kwh, Property property)
    {
        if (kwh <= 0) return 0m;

        if (!string.IsNullOrWhiteSpace(property.ElectricPricingMode) &&
            property.ElectricPricingMode.Contains("Bậc thang", StringComparison.OrdinalIgnoreCase))
        {
            int remaining = kwh;
            decimal total = 0m;
            foreach (var (cap, rate) in EvnTiers)
            {
                if (remaining <= 0) break;
                int usedInTier = Math.Min(remaining, cap);
                total += usedInTier * rate;
                remaining -= usedInTier;
            }
            return Math.Round(total, 0);
        }

        return kwh * property.ElectricUnitPrice;
    }
}


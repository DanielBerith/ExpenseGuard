using System.Globalization;

namespace ExpenseGuard.Domain.Common;

public static class Money
{
    public const int Decimals = 2;

    public static decimal Round(decimal value) => Math.Round(value, Decimals, MidpointRounding.AwayFromZero);

    public static bool HasValidScale(decimal value) => HasScaleAtMost(value, Decimals);

    public static bool HasScaleAtMost(decimal value, int decimals) => decimal.Round(value, decimals) == value;

    public static string Format(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}

using System.Globalization;

namespace Agendamiento.Domain.ValueObjects;

/// <summary>Amount in Colombian pesos. COP has no cents in practice, so values are whole numbers.</summary>
public readonly record struct Money
{
    private static readonly CultureInfo ColombianCulture = CultureInfo.GetCultureInfo("es-CO");

    public Money(decimal amount)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");
        }

        if (decimal.Truncate(amount) != amount)
        {
            throw new ArgumentException("COP amounts must be whole numbers.", nameof(amount));
        }

        Amount = amount;
    }

    public decimal Amount { get; }

    public static Money Zero => new(0);

    public static Money operator +(Money left, Money right) => new(left.Amount + right.Amount);

    public static Money Add(Money left, Money right) => left + right;

    /// <summary>Formats as "$ 35.000".</summary>
    public override string ToString() => "$ " + Amount.ToString("#,0", ColombianCulture);
}

using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Domain.Tests;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("3001234567", "+573001234567")]
    [InlineData("300 123 4567", "+573001234567")]
    [InlineData("(300) 123-4567", "+573001234567")]
    [InlineData("573001234567", "+573001234567")]
    [InlineData("+57 300 123 4567", "+573001234567")]
    [InlineData("6044441234", "+576044441234")]
    [InlineData("+1 (415) 555-0100", "+14155550100")]
    public void Normalizes_to_e164(string input, string expected)
    {
        Assert.True(PhoneNumber.TryParse(input, out var phone));
        Assert.Equal(expected, phone.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("300123456")]        // 9 digits
    [InlineData("+57 300 123 456")]  // Colombian number one digit short
    [InlineData("300-ABC-4567")]
    [InlineData("+0 300 123 4567")]
    public void Rejects_invalid_numbers(string? input) =>
        Assert.False(PhoneNumber.TryParse(input, out _));
}

public class SlugTests
{
    [Theory]
    [InlineData("Barbería El Poblado", "barberia-el-poblado")]
    [InlineData("  Spa & Uñas   Laureles ", "spa-unas-laureles")]
    [InlineData("Peluquería N°1", "peluqueria-n-1")]
    public void Builds_url_safe_slug(string text, string expected) =>
        Assert.Equal(expected, Slug.FromText(text).Value);

    [Theory]
    [InlineData("barberia-el-poblado", true)]
    [InlineData("ab", false)]
    [InlineData("Barberia", false)]
    [InlineData("-barberia", false)]
    [InlineData("barberia--poblado", false)]
    public void Validates_format(string value, bool valid) => Assert.Equal(valid, Slug.IsValid(value));
}

public class MoneyTests
{
    [Fact]
    public void Formats_in_colombian_style() => Assert.Equal("$ 35.000", new Money(35000).ToString());

    [Fact]
    public void Rejects_cents() => Assert.Throws<ArgumentException>(() => new Money(100.5m));

    [Fact]
    public void Rejects_negative() => Assert.Throws<ArgumentOutOfRangeException>(() => new Money(-1));
}

public class TimeRangeTests
{
    private static readonly DateTimeOffset Ten = new(2026, 3, 10, 10, 0, 0, TimeSpan.FromHours(-5));

    [Theory]
    [InlineData(0, 45, 30, 60, true)]    // 10:00-10:45 vs 10:30-11:00
    [InlineData(0, 30, 30, 60, false)]   // adjacent: end equals start
    [InlineData(0, 120, 30, 60, true)]   // one contains the other
    [InlineData(60, 90, 0, 30, false)]
    public void Overlap_uses_half_open_intervals(int aStart, int aEnd, int bStart, int bEnd, bool overlaps)
    {
        var a = new TimeRange(Ten.AddMinutes(aStart), Ten.AddMinutes(aEnd));
        var b = new TimeRange(Ten.AddMinutes(bStart), Ten.AddMinutes(bEnd));

        Assert.Equal(overlaps, a.Overlaps(b));
        Assert.Equal(overlaps, b.Overlaps(a));
    }

    [Fact]
    public void End_must_be_after_start() => Assert.Throws<ArgumentException>(() => new TimeRange(Ten, Ten));
}

public class AppointmentTokenTests
{
    [Fact]
    public void Plain_value_hashes_back_to_the_stored_hash()
    {
        var token = AppointmentToken.Generate();

        Assert.Equal(43, token.PlainValue.Length);
        Assert.True(AppointmentToken.TryHash(token.PlainValue, out var hash));
        Assert.Equal(token.Hash, hash);
    }

    [Fact]
    public void Two_tokens_are_different() =>
        Assert.NotEqual(AppointmentToken.Generate().PlainValue, AppointmentToken.Generate().PlainValue);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a token")]
    [InlineData("c2hvcnQ")]
    public void Malformed_values_are_rejected(string? value) => Assert.False(AppointmentToken.TryHash(value, out _));
}

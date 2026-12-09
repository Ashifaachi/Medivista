using MediVista.Api.Infrastructure;

namespace MediVista.Tests;

public class BarcodeTests
{
    [Theory]
    [InlineData("S2612100001")]
    [InlineData("A")]
    public void Code128_has_start_checksum_and_stop(string text)
    {
        var modules = Barcode128.Modules(text);
        // every symbol is 11 modules wide; the stop symbol is 13
        Assert.Equal(11 * (text.Length + 2) + 13, modules.Sum());
        Assert.Equal(new[] { 2, 1, 1, 2, 1, 4 }, modules.Take(6)); // Start B
        Assert.Equal(new[] { 2, 3, 3, 1, 1, 1, 2 }, modules.TakeLast(7)); // Stop
    }

    [Fact]
    public void Code128_checksum_is_weighted_sum_mod_103()
    {
        // "PJJ123C": 104 + 48*1 + 42*2 + 42*3 + 17*4 + 18*5 + 19*6 + 35*7 = 879; 879 mod 103 = 55 → pattern 311321
        var modules = Barcode128.Modules("PJJ123C");
        var checksumWidths = modules.Skip(6 + 7 * 6).Take(6);
        Assert.Equal("311321", string.Concat(checksumWidths));
    }

    [Fact]
    public void Code128_rejects_non_ascii() => Assert.Throws<ArgumentException>(() => Barcode128.Modules("ಅ"));
}

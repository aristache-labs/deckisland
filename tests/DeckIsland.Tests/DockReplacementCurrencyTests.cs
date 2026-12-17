using System.Globalization;
using DeckIsland.Core;
using C = DeckIsland.Core.DockReplacementCurrency;

internal static class DockReplacementCurrencyTests
{
    public static void Run(Action<string, bool> check)
    {
        var inv = CultureInfo.InvariantCulture;
        check("Dock currency: five figures", C.RateText(1.18354m, inv) == "1.1835" && C.RateText(0.844934m, inv) == "0.84493"
            && C.RateText(143.2071m, inv) == "143.21" && C.RateText(0.0123456m, inv) == "0.012346" && C.RateText(12345.6m, inv) == "12,346");
        check("Dock currency: no rate", C.RateText(0, inv) == "–");
        check("Dock currency: the culture's marks", C.RateText(4.97712m, CultureInfo.GetCultureInfo("de-DE")) == "4,9771");
        check("Dock currency: the converter's pair", C.Pair("", "", "RON") == ("RON", "USD") && C.Pair("", "", "USD") == ("USD", "EUR") && C.Pair("GBP", "EUR", "RON") == ("GBP", "EUR"));
        check("Dock currency: widest", C.Widest("1.1835") == "8.8888");
    }
}

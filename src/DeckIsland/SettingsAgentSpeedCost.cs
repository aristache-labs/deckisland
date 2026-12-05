using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// "费用" (AgentSpeedCostPage), under Agent speed: the currency, the live value unit, which sources are subscriptions and whether
// subscriptions are still counted at their API-equivalent cost. The price table itself is the Model prices page (4).
public sealed partial class SettingsWindow
{
    internal const int AgentSpeedCostPage = 43;

    private void AgentSpeedCostSettings()
    {
        var codes = _app.Rates.Codes is { Count: > 0 } known ? known : CommonCurrencies;
        int chosen = Math.Max(0, codes.ToList().IndexOf(S.ConverterBaseCurrency));
        var currency = ProfileCombo(Loc.T("货币", "Currency"), [.. codes.Select(code => _app.Rates.NameOf(code) is var name && name != code ? $"{code} · {name}" : code)], chosen,
            index => { Change(s => s.ConverterBaseCurrency = codes[index]); ShowPage(AgentSpeedCostPage); }, width: 240);
        var rate = S.ConverterBaseCurrency == "USD" ? "" : _app.Rates.Convert(1m, "USD", S.ConverterBaseCurrency) is { } one
            ? "\n$1 = " + one.ToString("0.####", CultureInfo.InvariantCulture) + " " + S.ConverterBaseCurrency
              + (_app.Rates.UpdatedAt is { } at ? " · " + at.LocalDateTime.ToString("d", CultureInfo.CurrentUICulture) : "") : "";
        Target.Children.Add(OptionsCard(Loc.T("费用", "Cost"), "",
            ChoiceRow(Loc.T("货币", "Currency"), Loc.T("按每个模型官方 API 标价 × token 数估算。这不是你的实际账单：订阅、免费额度和折扣都不计入。",
                "Estimated from each model's official API list prices × tokens. It is not your actual bill: subscriptions, free tiers and discounts are not included.") + rate, currency),
            ChoiceRow(Loc.T("实时数值", "Live value"), Loc.T("用于折叠栏和仪表盘。每个圆环有自己的单位。", "Used by the collapsed bar and the dashboard. Each floating orb has its own unit."),
                ProfileCombo(Loc.T("实时数值", "Live value"), ["tok/s", SpeedMoneyUnit()], (int)S.SpeedUnit, index => Change(s => s.SpeedUnit = (SpeedUnit)index), width: 150))));

        var rows = SpeedSources.Catalog.Select(source => SwitchRow(source.Name, "", S.SpeedSubscriptions.Contains(source.Id), value => Change(s =>
        {
            s.SpeedSubscriptions.Remove(source.Id);
            if (value) s.SpeedSubscriptions.Add(source.Id);
        }))).ToArray();
        Target.Children.Add(OptionsCard(Loc.T("订阅", "Subscriptions"),
            Loc.T("通过包月方案（例如 Claude Max 或 ChatGPT Pro）使用的来源不按 token 计费。标为订阅的来源默认不计入费用。",
                "Sources you use through a flat-rate plan (such as Claude Max or ChatGPT Pro) aren't billed per token. Sources marked as subscriptions are left out of costs by default."), rows));
        Target.Children.Add(OptionsCard(Loc.T("订阅费用", "Subscription cost"), "",
            SwitchRow(Loc.T("按 API 等价费用计入订阅", "Count subscriptions at API-equivalent cost"),
                Loc.T("打开后，仪表盘和用量历史的费用包含订阅来源。只选一个来源时总是显示它的 API 等价费用。", "When on, the dashboard and usage history include subscription sources in their costs. A single selected source always shows its API-equivalent cost."),
                S.SpeedCountSubscriptions, value => Change(s => s.SpeedCountSubscriptions = value)),
            ChoiceRow(Loc.T("价格表", "Price table"), Loc.T("每个模型的单价。", "The unit price of each model."), ActionButton(Loc.T("查看价格", "View prices"), () => ShowPage(4)))));
    }
}

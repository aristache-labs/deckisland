using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AgentSpeed.Core.Network;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    internal const int AgentSpeedCostPage = 43;
    private const string CostRefreshGlyph = "M 3,7 A 5,5 0 0 1 12,4 L 14,6 M 14,2 V 6 H 10 M 13,9 A 5,5 0 0 1 4,12 L 2,10 M 2,14 V 10 H 6";

    private void AgentSpeedCostSettings()
    {
        _app.EnsureSpeedHistory();
        var codes = (_app.Rates.Codes is { Count: > 0 } known ? known : CommonCurrencies)
            .Append("RON").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var baseCode = S.ConverterBaseCurrency;
        var currency = ProfileCombo(Loc.T("货币", "Currency"), [.. codes.Select(code => code == "RON" ? Loc.T("RON · 罗马尼亚列伊", "RON · Romanian leu (lei)")
            : _app.Rates.NameOf(code) is var name && name != code ? $"{code} · {name}" : code)],
            Math.Max(0, codes.IndexOf(baseCode)), index =>
            {
                Change(s => s.ConverterBaseCurrency = codes[index]);
                ShowPage(AgentSpeedCostPage);
                _ = RefreshCostRates(codes[index], false);
            }, width: 240);
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 2,4 H 14 V 12 H 2 Z M 2,7 H 14 M 10,10 H 12",
            Loc.T("货币", "Currency"), Loc.T("按各模型的 API 标价估算。实际账单取决于订阅、免费额度和折扣。",
                "Estimates use each model’s API list prices. Your actual bill depends on subscriptions, free tiers, and discounts."), currency)));

        var rate = baseCode == "USD" ? 1m : _app.Rates.Convert(1m, "USD", baseCode);
        var rateText = rate is { } amount
            ? "$1 = " + App.SpeedAmount(amount.ToString("0.####", CultureInfo.CurrentCulture), App.SpeedSymbol(baseCode))
                + (_app.Rates.DateFor("USD", baseCode) is { } date ? " · " + date.ToString("d") : "")
            : Loc.T("暂无汇率", "Exchange rate unavailable");
        var refresh = AgentSpeedButton(Loc.T("刷新汇率", "Refresh Rates"), () => _ = RefreshCostRates(baseCode, true));
        var credit = CostLink(Loc.T("汇率来源", "Rates by CursBNR"), "https://www.cursbnr.ro/");
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow(CostRefreshGlyph, rateText, _app.Rates.LastError ?? "", refresh, credit), 24));

        var choices = DockChoices("AgentSpeedCostUnit", [("tok/s", SpeedUnit.Tokens),
            (Loc.T("费用", "Cost") + " (" + App.SpeedSymbol(baseCode) + "/s)", SpeedUnit.Cost)], S.SpeedUnit,
            unit => Change(s => s.SpeedUnit = unit));
        choices.Width = 180;
        var units = SegmentBorder(choices);
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 2,11 A 6,6 0 1 1 14,11 M 8,11 L 12,5 M 4,8 L 5,9 M 8,4 V 6",
            Loc.T("实时数值", "Live Value"), Loc.T("用于仪表盘。每个圆环有自己的单位。",
                "Used by the dashboard. Each orb has its own unit."), units), 24));

        CostHeading(Loc.T("订阅", "Subscriptions"), Loc.T("标为订阅的来源默认不计入 API 等价费用。",
            "Mark flat-rate plans such as Claude Max or ChatGPT Pro to exclude them from API-equivalent costs by default."));
        var subscriptions = new StackPanel();
        foreach (var source in SpeedSources.Catalog)
        {
            if (subscriptions.Children.Count > 0)
                subscriptions.Children.Add(new Border { Height = 1, Background = UI.Brush(_palette.RowDivider) });
            var toggle = CostToggle(S.SpeedSubscriptions.Contains(source.Id), source.Name, value => Change(s =>
            {
                s.SpeedSubscriptions.Remove(source.Id);
                if (value) s.SpeedSubscriptions.Add(source.Id);
            }));
            var row = AgentSpeedRow(null, Loc.T(source.Id == SpeedSources.ClaudeDesktop ? "Claude 桌面版" : source.Name, source.Name), "", toggle);
            var marker = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = UI.Brush(source.Colour),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            row.Children.Add(marker);
            subscriptions.Children.Add(row);
        }
        Target.Children.Add(AgentSpeedCard(subscriptions));
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow(CostRefreshGlyph, Loc.T("按 API 等价费用计入订阅", "Count Subscriptions at API-Equivalent Cost"),
            Loc.T("打开后，仪表盘和用量历史的费用包含订阅来源。", "Include subscription sources in dashboard and Usage History costs."),
            CostToggle(S.SpeedCountSubscriptions, Loc.T("计入订阅费用", "Count subscription costs"), value => Change(s => s.SpeedCountSubscriptions = value))), 24));

        CostHeading(Loc.T("价格表", "Price Table"));
        var table = _app.SpeedPriceTable;
        var sync = _app.SpeedPriceSync;
        var version = Loc.T($"版本 {table.Version} · 更新于 {table.Updated} · {table.Models.Count} 个模型",
            $"Version {table.Version} · updated {table.Updated} · {table.Models.Count} models");
        var checkedAt = sync?.LastChecked?.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);
        var status = sync?.Error ?? (checkedAt is null ? Loc.T("尚未检查更新", "Update check pending")
            : Loc.T("上次检查 ", "Last checked ") + checkedAt);
        var check = AgentSpeedButton(Loc.T("立即检查", "Check Now"), () => _ = CheckCostPriceTable());
        var provenance = sync?.IsDownloaded == true ? Loc.T("已下载", "Downloaded") : Loc.T("内置", "Built-in");
        var links = new StackPanel { Orientation = Orientation.Horizontal, Children =
        {
            CostLink(Loc.T("查看价格和来源 ↗", "View Prices and Sources ↗"), PriceCatalogSync.SourcePage),
            TextLine("    ·    " + provenance, 12, TextSecondary)
        }};
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 4,2 H 10 L 13,5 V 14 H 4 Z M 10,2 V 5 H 13", version, status, check, links)));
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow(CostRefreshGlyph, Loc.T("每日更新价格", "Update Prices Daily"),
            Loc.T("从 GitHub 下载 Agent Speed 的公开价格表。", "Downloads the public price table from the Agent Speed project on GitHub."),
            CostToggle(S.SpeedSyncPrices, Loc.T("每日更新价格", "Update Prices Daily"), value => Change(s => s.SpeedSyncPrices = value)))));

        var unpriced = _app.SpeedHistoryHub.Days.Where(d => d.Day == DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .SelectMany(d => d.Unpriced.Facts).Select(f => f.Fact.Model).Distinct().Take(8).ToArray();
        if (unpriced.Length > 0)
        {
            var names = string.Join(", ", unpriced.Select(name => string.IsNullOrEmpty(name) ? Loc.T("缺少模型信息", "No model metadata") : name));
            Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 8,1 A 7,7 0 1 1 7.99,1 M 8,7 V 11 M 8,4 V 5",
                Loc.T("今日无价格的模型 · ", "Models without a price today · ") + names, "")));
        }
    }

    private async Task RefreshCostRates(string code, bool force)
    {
        try { await _app.Rates.RefreshAsync(code, force, _app.Lifetime.Token); }
        catch (OperationCanceledException) when (_app.Lifetime.IsCancellationRequested) { return; }
        if (_page == AgentSpeedCostPage && IsLoaded && S.ConverterBaseCurrency == code) ShowPage(AgentSpeedCostPage);
    }

    private async Task CheckCostPriceTable()
    {
        await _app.CheckSpeedPricesAsync(force: true);
        if (_page == AgentSpeedCostPage && IsLoaded) ShowPage(AgentSpeedCostPage);
    }

    // The look of the Data sources page: its cards, rows, toggles and text sizes.
    private CheckBox CostToggle(bool value, string name, Action<bool> changed) => Toggle(value, name, changed);

    private Border AgentSpeedCard(FrameworkElement content, double gap = 8)
    {
        var card = RowsCard([content]);
        card.Margin = new Thickness(0, 0, 0, gap);
        return card;
    }

    private void CostHeading(string title, string? help = null)
    {
        var heading = TextLine(title, 13, TextPrimary, FontWeights.SemiBold);
        heading.Margin = new Thickness(0, 12, 0, help is null ? 8 : 0);
        Target.Children.Add(heading);
        if (help is null) return;
        var detail = TextLine(help, 12, TextTertiary);
        detail.TextWrapping = TextWrapping.Wrap;
        detail.Margin = new Thickness(0, 3, 0, 8);
        Target.Children.Add(detail);
    }

    private Button AgentSpeedButton(string label, Action click)
    {
        var button = ActionButton(label, click);
        button.Style = (Style)FindResource("SettingsOutlineButton");
        return button;
    }

    private Button CostLink(string label, string url)
    {
        var link = Link(label, url);
        link.SetResourceReference(ForegroundProperty, "SettingsAccentText");
        link.HorizontalAlignment = HorizontalAlignment.Left;
        return link;
    }

    private Grid AgentSpeedRow(string? glyph, string title, string help, FrameworkElement? control = null, FrameworkElement? detailLink = null)
    {
        var row = new Grid { Margin = new Thickness(20, 12, 20, 12) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (glyph is not null)
        {
            var icon = Stroke(glyph, 24, 24, TextSecondary);
            icon.StrokeThickness = 1.3; icon.VerticalAlignment = VerticalAlignment.Center; icon.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(icon);
        }
        var heading = TextLine(title, 13, TextPrimary, FontWeights.SemiBold);
        heading.TextWrapping = TextWrapping.Wrap;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { heading } };
        if (help.Length > 0)
        {
            var detail = TextLine(help, 12, TextTertiary);
            detail.TextWrapping = TextWrapping.Wrap;
            detail.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(detail);
        }
        if (detailLink is not null)
        {
            detailLink.Margin = new Thickness(0, 4, 0, 0);
            text.Children.Add(detailLink);
        }
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        if (control is not null)
        {
            control.Margin = new Thickness(16, 0, 0, 0);
            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 2);
            row.Children.Add(control);
        }
        return row;
    }
}

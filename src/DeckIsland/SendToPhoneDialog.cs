using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.ClipboardSync;

namespace DeckIsland;

// "Send to phone": a QR code that opens a page with the chosen files on a phone in the same network. The files are offered while this
// window is open, for ten minutes at most (PhoneShare).
internal sealed class SendToPhoneDialog : ControlDialog
{
    private static SendToPhoneDialog? _open;

    /// <summary>One at a time: another choice of files takes the place of the one before.</summary>
    public static void Show(SettingsTheme theme, IReadOnlyList<string> files) { _open?.Close(); _open = new(theme, files); _open.Show(); _open.Activate(); }

    private SendToPhoneDialog(SettingsTheme theme, IReadOnlyList<string> files) : base(theme, Loc.T("发送到手机", "Send to phone"))
    {
        Add(files.Count == 1 ? Path.GetFileName(files[0]) : Loc.T($"{files.Count} 个文件", $"{files.Count} files"), 6);
        PhoneShare? share = null;
        var host = LanNetwork.Interfaces().FirstOrDefault();
        try { if (host is not null) share = new PhoneShare(files, (Loc.T("来自电脑的文件", "Files from your PC"), Loc.T("点按文件即可下载。", "Tap a file to download it."))); }
        catch (SocketException) { }
        if (share is null || host is null)
            Add(host is null ? Loc.T("未找到局域网。请将电脑连接到与手机相同的网络。", "No local network found. Connect this PC to the network the phone is on.")
                : Loc.T("Windows 不允许打开连接。", "Windows did not allow the connection."), 18, color: Palette.Primary);
        else
        {
            string link = share.Link(host.Address);
            var qr = new Image { Width = 208, Height = 208, Source = SettingsWindow.Qr(link) };
            AutomationProperties.SetName(qr, Loc.T("打开下载页面的二维码", "QR code that opens the download page"));
            Body.Children.Add(new Border { Child = qr, Background = Brushes.White, CornerRadius = new CornerRadius(12), Padding = new Thickness(6), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            var status = Add("", 14, color: Palette.Primary);
            status.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            void Tell() => status.Text = (share.Ended ? Loc.T("链接已过期。", "The link has expired.") : Loc.T($"用手机扫描。链接在 {share.Until:HH:mm} 前有效。", $"Scan it with the phone. The link works until {share.Until:t}."))
                + (share.Downloads > 0 ? Loc.T($" 已下载 {share.Downloads} 次。", $" Downloaded {share.Downloads} {(share.Downloads == 1 ? "time" : "times")}.") : "");
            Tell();
            share.Changed += () => Dispatcher.BeginInvoke(() => { Tell(); qr.Opacity = share.Ended ? .15 : 1; });
            Add(Loc.T("手机须在同一网络。文件通过局域网以未加密的 HTTP 发送，请只在信任的网络中使用。Windows 防火墙可能会询问一次。关闭此窗口即停止。",
                "The phone must be on the same network. Files travel over the local network as plain HTTP, not encrypted, so use it on a network you trust. Windows Firewall may ask once. Closing this window ends it."), 10, size: 12);
        }
        Closed += (_, _) => { share?.Dispose(); if (_open == this) _open = null; };
        var close = new Button { Content = Loc.T("关闭", "Close"), Style = (Style)FindResource("ControlDialogPrimaryButton"), MinWidth = 84, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        close.Click += (_, _) => Close();
        Body.Children.Add(close);
        Content = new Border { Padding = new Thickness(24), Child = Body };
    }
}

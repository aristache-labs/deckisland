using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Under a copied picture in its details: Copy text, and the QR code in it when there is one. Nothing is opened by itself.
public partial class MainWindow
{
    private FrameworkElement PictureDetail(FrameworkElement original)
    {
        if (original is not Border { Child: Image { Source: BitmapSource picture } } || !picture.IsFrozen) return original;
        bool closed = false;
        var status = DecodeLabel("", Look.Secondary);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(8, 0, 0, 0);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        Button copy = null!;
        copy = PillButton(Loc.T("复制文字", "Copy text"), false, CopyText);
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { copy, status } };
        var under = new StackPanel { Children = { line } };
        DockPanel.SetDock(under, System.Windows.Controls.Dock.Bottom);
        var panel = new DockPanel { Children = { under, original } };
        panel.Unloaded += (_, _) => closed = true;
        panel.Loaded += (_, _) => closed = false;
        FindQr();
        return panel;

        async void CopyText()
        {
            if (!PictureReader.CanReadText)
            {
                status.Text = Loc.T("请先在 Windows 语言设置中添加支持文字识别的语言。", "Add a language with text recognition in Windows' language settings first.");
                return;
            }
            copy.IsEnabled = false;
            status.Text = Loc.T("正在识别…", "Reading…");
            string? text = await Task.Run(() => PictureReader.ReadText(picture));
            copy.IsEnabled = true;
            if (closed) return;
            status.Text = text switch
            {
                null => Loc.T("无法识别", "Couldn't read it"),
                "" => Loc.T("没有找到文字", "No text found"),
                _ => _app.Shelf.Put(ShelfService.TextData(text)) ? Loc.T("已复制", "Copied") : Loc.T("剪贴板正被占用", "The clipboard is in use"),
            };
        }

        async void FindQr()
        {
            if (await Task.Run(() => PictureReader.ReadQr(picture)) is not { Length: > 0 } text || closed || !CanDecodeClipboard) return;
            under.Children.Add(QrRow(text));
        }
    }

    private FrameworkElement QrRow(string text)
    {
        var kind = PictureText.Kind(text);
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (kind != PictureText.QrKind.Secret)
        {
            Button copy = null!;
            copy = PillButton(Loc.T("复制", "Copy"), false, () => { if (_app.Shelf.Put(ShelfService.TextData(text))) copy.ToolTip = Loc.T("已复制", "Copied"); });
            Add(copy);
            // The whole address is read before it is opened.
            if (kind == PictureText.QrKind.Link) Add(PillButton(Loc.T("打开链接", "Open link"), true, () => OpenFile(text)));
        }
        var words = DecodeLabel(kind == PictureText.QrKind.Secret ? Loc.T("二维码：两步验证密钥，可在保险库中导入", "QR code: a two-step sign-in key; import it in the Vault") : $"QR: {text}", Look.Primary);
        words.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(new ScrollViewer { Content = words, MaxHeight = 48, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        return row;

        void Add(Button button)
        {
            button.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
            row.Children.Add(button);
        }
    }
}

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// "Ask AI" in the Dock's search: the switch, the service, its key and a test that carries nothing out.
public partial class SettingsWindow
{
    private void AddSearchAi(ICollection<FrameworkElement> rows, DockReplacementSettings d)
    {
        rows.Add(DockSwitch(Loc.T("在搜索中询问 AI", "Ask AI in the search"), d.SearchAi, v => d.SearchAi = v,
            Loc.T("用任何语言说出要做的事。只有选择“问 AI”时，才会把那句话和固定的命令列表发送到下面的服务；不会发送搜索结果、文件名、窗口标题或歌曲。",
                "Say what to do in any language. Only when you choose “Ask AI” are that sentence and a fixed list of commands sent to the service below; never results, file names, window titles or songs."), rebuild: true));
        if (!d.SearchAi) return;
        rows.Add(DockField(Loc.T("服务地址", "Service address"), d.SearchAiAddress, "https://api.openai.com/v1", v => v.Length == 0 || DockAiCommands.Address(v) is not null ? v : null, v => d.SearchAiAddress = v,
            Loc.T("任何兼容 OpenAI 的服务，例如 OpenAI（https://api.openai.com/v1）、OpenRouter（https://openrouter.ai/api/v1）、Gemini（https://generativelanguage.googleapis.com/v1beta/openai）或本机的 Ollama（http://localhost:11434/v1）。须使用 HTTPS，本机除外。",
                "Any service compatible with OpenAI, such as OpenAI (https://api.openai.com/v1), OpenRouter (https://openrouter.ai/api/v1), Gemini (https://generativelanguage.googleapis.com/v1beta/openai) or Ollama on this PC (http://localhost:11434/v1). HTTPS is required, except on this PC.")));
        rows.Add(DockField(Loc.T("模型", "Model"), d.SearchAiModel, Loc.T("模型名称", "Model name"), v => v.Length <= 100 && !v.Any(char.IsControl) ? v : null, v => d.SearchAiModel = v,
            Loc.T("服务所列的模型名称。小而快的模型就够用。", "The model’s name as the service lists it. A small, fast one is enough.")));
        rows.Add(SearchAiKey(d));
        rows.Add(SearchAiTest());
    }

    private FrameworkElement SearchAiKey(DockReplacementSettings d)
    {
        string title = Loc.T("API 密钥", "API key");
        var box = new PasswordBox { MaxLength = 4096, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, Foreground = UI.Brush(TextPrimary), CaretBrush = UI.Brush(_palette.Accent) };
        // Drawn as the text fields beside it (SettingsField), which has no style for a password.
        var field = new Border { Width = 180, Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = box };
        field.SetResourceReference(Border.BackgroundProperty, "SettingsInput");
        void Edge() => field.SetResourceReference(Border.BorderBrushProperty, box.IsKeyboardFocused ? "SettingsAccent" : "SettingsInputBorder");
        Edge(); box.IsKeyboardFocusedChanged += (_, _) => Edge();
        AutomationProperties.SetName(box, title);
        var note = DockCaption("");
        bool Kept() => DockAiCommands.Address(d.SearchAiAddress) is { } address && DockAiRun.ReadKey(_app, address).Length > 0;
        Button forget = null!;
        forget = ActionButton(Loc.T("移除", "Remove"), () => { if (DockAiCommands.Address(d.SearchAiAddress) is { } address) DockAiRun.WriteKey(_app, address, ""); Tell(); });
        forget.Style = (Style)FindResource("SettingsOutlineButton"); forget.Margin = new Thickness(8, 0, 0, 0);
        void Tell()
        {
            bool kept = Kept();
            forget.Visibility = kept ? Visibility.Visible : Visibility.Collapsed;
            note.Text = kept ? Loc.T("已保存，仅用于此服务地址。输入新密钥可替换。", "Saved, for this service address only. Type a new one to replace it.")
                : Loc.T("加密保存在本机，仅用于此服务地址。本机的服务不需要密钥。", "Kept encrypted on this PC, for this service address only. A service on this PC needs none.");
        }
        void Save()
        {
            string key = box.Password.Trim();
            if (key.Length == 0) return;
            if (DockAiCommands.Address(d.SearchAiAddress) is not { } address) { note.Text = Loc.T("请先填写服务地址。", "Enter the service address first."); return; }
            box.Clear();
            if (key.Any(c => c is <= ' ' or > '~') || !DockAiRun.WriteKey(_app, address, key)) { note.Text = Loc.T("无法保存此密钥。", "This key could not be saved."); return; }
            Tell();
        }
        box.LostKeyboardFocus += (_, _) => Save();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Save(); e.Handled = true; } };
        Tell();
        return Row(title, new StackPanel { Orientation = Orientation.Horizontal, Children = { field, forget } }, note);
    }

    private FrameworkElement SearchAiTest()
    {
        var note = DockCaption(Loc.T("发送一句示例，不会执行任何操作。", "Sends a sample sentence and carries nothing out."));
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        Button test = null!;
        test = ActionButton(Loc.T("测试", "Test"), async () =>
        {
            if (DockAiRun.Setup(_app) is not { } setup) { note.Text = Loc.T("请先填写地址、模型和密钥。", "Enter the address, the model and the key first."); return; }
            test.IsEnabled = false; note.Text = Loc.T("正在询问…", "Asking…");
            using var ai = new DockAiCommands();
            var answer = await ai.AskAsync(setup.Address, setup.Model, setup.Key, "Set the volume to 30", default);
            test.IsEnabled = true;
            note.Text = answer.Command is { Kind: DockAiKind.Volume, Number: 30 } ? Loc.T("可以使用。", "It works.") : answer.Command is null ? DockAiRun.Problem(answer.Problem)
                : Loc.T("服务有回答，但没有理解示例。请试试其他模型。", "The service answered but misread the sample. Try another model.");
        });
        test.Style = (Style)FindResource("SettingsOutlineButton");
        return Row(Loc.T("测试连接", "Test the connection"), test, note);
    }
}

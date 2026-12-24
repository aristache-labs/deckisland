using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace DeckIsland.Core;

public enum DockAiKind { Volume, Mute, Brightness, Wifi, Bluetooth, Airplane, NightLight, DoNotDisturb, EnergySaver, DarkMode, Media, OpenApp, OpenSettings, Weather }
/// <summary>One command: Number for a level, On for a switch, Text for an app's name, a page or what the player does.</summary>
public sealed record DockAiCommand(DockAiKind Kind, int Number = 0, bool On = false, string Text = "");
public enum DockAiProblem { None, Address, Key, Model, Busy, Refused, Offline, Slow, NotUnderstood, Unreadable }
public sealed record DockAiAnswer(DockAiCommand? Command, DockAiProblem Problem = DockAiProblem.None);

// "Ask AI": a sentence in any language, sent with a fixed list of commands to a service the user chose, which names one of them. The reply
// is data and never trusted: only a command of the list with a value inside its limits comes out of Read, whatever the service answers.
// There is nothing in the list that deletes, turns the PC off, runs text, opens a path or an address, or sends a message.
public sealed class DockAiCommands : IDisposable
{
    public const int MaxSentence = 300;
    private const int MaxReply = 64 * 1024, MaxName = 60;
    public static readonly IReadOnlyList<string> Pages = ["general", "dock", "widgets", "appearance", "shortcuts", "calendar", "mail", "devices"];
    private static readonly string[] MediaActions = ["play", "pause", "next", "previous"];
    private static readonly Dictionary<string, DockAiKind> Switches = new()
    {
        ["mute"] = DockAiKind.Mute, ["wifi"] = DockAiKind.Wifi, ["bluetooth"] = DockAiKind.Bluetooth, ["airplane_mode"] = DockAiKind.Airplane, ["night_light"] = DockAiKind.NightLight,
        ["do_not_disturb"] = DockAiKind.DoNotDisturb, ["energy_saver"] = DockAiKind.EnergySaver, ["dark_mode"] = DockAiKind.DarkMode
    };
    private static readonly string Instructions = $$"""
        You turn a sentence, in any language, into one command for a Windows PC. Reply with one JSON object and nothing else: {"command": NAME, "value": VALUE}.
        volume, brightness: a whole number from 0 to 100.
        {{string.Join(", ", Switches.Keys)}}: true or false.
        media: one of "{{string.Join("\", \"", MediaActions)}}".
        open_app: the app's name as a string.
        open_settings: one of "{{string.Join("\", \"", Pages)}}".
        weather: true, to tell the weather.
        none: null, when the sentence asks for anything else or for more than one thing.
        """;
    private readonly HttpClient _http;

    public DockAiCommands(HttpMessageHandler? handler = null, TimeSpan? limit = null) =>
        // No redirects: the key would go to an address nobody chose.
        _http = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = limit ?? TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = MaxReply };

    /// <summary>The service's address when it may be used: HTTPS, or HTTP on this PC, with nothing after its path. Else null.</summary>
    public static Uri? Address(string url)
    {
        try { return ProviderCatalog.ValidateUrl(url.Trim()) is { Query.Length: 0 } uri ? uri : null; }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>A key as it is kept: with the service it was given for. Another address, typed or restored from a backup, never gets it.</summary>
    public static string Bind(string key, Uri address) => address.GetLeftPart(UriPartial.Authority) + "\n" + key;
    /// <summary>The key for this address; empty when there is none or it belongs to another service.</summary>
    public static string KeyFor(string kept, Uri address)
    {
        string own = Bind("", address);
        return kept.StartsWith(own, StringComparison.Ordinal) ? kept[own.Length..] : "";
    }

    /// <summary>Asks the service. Never throws for its answer or the network; cancelling does.</summary>
    public async Task<DockAiAnswer> AskAsync(Uri address, string model, string key, string sentence, CancellationToken token)
    {
        string root = address.AbsoluteUri.TrimEnd('/');
        using var request = new HttpRequestMessage(HttpMethod.Post, root.EndsWith("/chat/completions", StringComparison.Ordinal) ? root : root + "/chat/completions");
        // Only what every service takes: some models refuse a temperature or a token limit.
        request.Content = JsonContent.Create(new { model, messages = new[] { new { role = "system", content = Instructions }, new { role = "user", content = sentence.Length > MaxSentence ? sentence[..MaxSentence] : sentence } } });
        try
        {
            if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var reply = await _http.SendAsync(request, token);
            if (reply.StatusCode != HttpStatusCode.OK)
                return new(null, reply.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => DockAiProblem.Key,
                    HttpStatusCode.NotFound => DockAiProblem.Model,
                    HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired => DockAiProblem.Busy,
                    >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest => DockAiProblem.Address,
                    _ => DockAiProblem.Refused
                });
            string said = Content(await reply.Content.ReadAsStringAsync(token));
            // "none" is the service's own answer; anything else that is no command is a model that did not keep to the form.
            return Read(said) is { } command ? new(command) : new(null, Object(said).Contains("\"none\"", StringComparison.Ordinal) ? DockAiProblem.NotUnderstood : DockAiProblem.Unreadable);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(null, DockAiProblem.Slow); }
        catch (HttpRequestException) { return new(null, DockAiProblem.Offline); }
        catch (FormatException) { return new(null, DockAiProblem.Key); }
        // A reply in a character set there is none of.
        catch (InvalidOperationException) { return new(null, DockAiProblem.Refused); }
    }

    private static string Content(string reply)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            return json.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("choices", out var choices) && choices is { ValueKind: JsonValueKind.Array } && choices.GetArrayLength() > 0
                && choices[0] is { ValueKind: JsonValueKind.Object } first && first.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String ? content.GetString()! : "";
        }
        catch (JsonException) { return ""; }
    }

    /// <summary>The command a reply names; null for anything but exactly one of the list, with a value inside its limits.</summary>
    public static DockAiCommand? Read(string text)
    {
        text = Object(text);
        try
        {
            using var json = JsonDocument.Parse(text);
            if (json.RootElement.ValueKind != JsonValueKind.Object || json.RootElement.EnumerateObject().Count() != 2
                || !json.RootElement.TryGetProperty("command", out var name) || name.ValueKind != JsonValueKind.String || !json.RootElement.TryGetProperty("value", out var value)) return null;
            string command = name.GetString()!, said = value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
            if (Switches.TryGetValue(command, out var kind)) return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? new(kind, On: value.GetBoolean()) : null;
            return command switch
            {
                "volume" or "brightness" when value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int level) && level is >= 0 and <= 100 => new(command == "volume" ? DockAiKind.Volume : DockAiKind.Brightness, level),
                "weather" when value.ValueKind == JsonValueKind.True => new(DockAiKind.Weather),
                "media" when MediaActions.Contains(said) => new(DockAiKind.Media, Text: said),
                "open_settings" when Pages.Contains(said) => new(DockAiKind.OpenSettings, Text: said),
                "open_app" when said.Trim().Length is > 0 and <= MaxName && !said.Any(char.IsControl) => new(DockAiKind.OpenApp, Text: said.Trim()),
                _ => null
            };
        }
        catch (JsonException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    // The object in a reply, without the thoughts, fence or words a small model puts around it. Two objects stay two, and are refused.
    private static string Object(string text)
    {
        if (text.IndexOf("</think>", StringComparison.Ordinal) is >= 0 and var thought) text = text[(thought + 8)..];
        int start = text.IndexOf('{'), end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : "";
    }

    /// <summary>Whether it is asked about first: it opens an app, or can cut the connection.</summary>
    public static bool Asks(DockAiCommand command) => command.Kind is DockAiKind.OpenApp or DockAiKind.Wifi or DockAiKind.Bluetooth or DockAiKind.Airplane;

    /// <summary>The installed app of this name, from the PC's own list: the name itself, else the only one that starts with it.</summary>
    public static (string Name, string Path)? App(string name, IEnumerable<(string Name, string Path)> installed)
    {
        var all = installed.ToList();
        var same = all.Where(app => app.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (same.Count == 0) same = all.Where(app => app.Name.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        return same.Count == 1 || same.Count > 1 && same.All(app => app.Name == same[0].Name) ? same[0] : null;
    }

    public void Dispose() => _http.Dispose();
}

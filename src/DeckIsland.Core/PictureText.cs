using System.Text.RegularExpressions;

namespace DeckIsland.Core;

/// <summary>What is made of the text and the QR code read in a copied picture.</summary>
public static partial class PictureText
{
    public enum QrKind { Text, Link, Secret }

    /// <summary>The lines as one text; Windows puts a space between the characters of Chinese and Japanese, which is taken out.</summary>
    public static string Join(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines.Select(line => BetweenCjk().Replace(line, "").Trim())).Trim();

    /// <summary>Secret: the key of a two-step sign-in, which is never shown. A Link is http or https only.</summary>
    public static QrKind Kind(string text) => text.StartsWith("otpauth", StringComparison.OrdinalIgnoreCase) ? QrKind.Secret : Shelf.IsLink(text) ? QrKind.Link : QrKind.Text;

    [GeneratedRegex(@"(?<=[\u3000-\u30FF\u3400-\u9FFF\uFF00-\uFFEF]) (?=[\u3000-\u30FF\u3400-\u9FFF\uFF00-\uFFEF])")] private static partial Regex BetweenCjk();
}

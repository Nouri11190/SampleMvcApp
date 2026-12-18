using System.Globalization;
using System.Text.RegularExpressions;

namespace SampleMvcApp.Services;

public static class AddressValidator
{
    public static string NormalizeDomain(string input)
    {
        var value = (input ?? "").Trim().TrimEnd('.');
        try { value = new IdnMapping().GetAscii(value).ToLowerInvariant(); }
        catch (ArgumentException) { throw new InvalidOperationException("Enter a valid international or standard domain name."); }

        var labels = value.Split('.');
        if (value.Length > 253 || labels.Length < 2 ||
            Uri.CheckHostName(value) != UriHostNameType.Dns ||
            labels.Any(label => !Regex.IsMatch(label, @"^(?!-)[a-z0-9-]{1,63}(?<!-)$")))
            throw new InvalidOperationException("Enter a valid domain name, such as example.com. Each label must use letters, numbers or hyphens, and cannot start or end with a hyphen.");

        return value;
    }

    public static string NormalizeMailboxLocalPart(string input)
    {
        var localPart = (input ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(localPart, @"^[a-z0-9][a-z0-9._+-]{0,63}$") ||
            localPart.EndsWith('.') || localPart.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("Use 1–64 characters: letters, numbers, dots, underscores, plus signs or hyphens. Dots cannot be repeated or appear at the end.");

        return localPart;
    }
}

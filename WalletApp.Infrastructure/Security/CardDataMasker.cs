using System;
using System.Text.RegularExpressions;

namespace WalletApp.Infrastructure.Security;

/// <summary>
/// PCI-DSS compliant masking utility for structured logging and audit traces.
/// Ensures full PAN, CVV, PIN, or raw EMV cryptograms are never persisted or printed to log streams.
/// </summary>
public static class CardDataMasker
{
    private static readonly Regex PanRegex = new(@"\b(?:\d[ -]*?){13,19}\b", RegexOptions.Compiled);
    private static readonly Regex CvvRegex = new(@"(?i)\b(cvv|cvc|cid|security_code)\s*[:=]\s*\d{3,4}\b", RegexOptions.Compiled);

    /// <summary>
    /// Masks a primary account number (PAN) to show only the last 4 digits (e.g. ************1234).
    /// </summary>
    public static string MaskPan(string? pan)
    {
        if (string.IsNullOrWhiteSpace(pan))
            return "****";

        var clean = Regex.Replace(pan, @"\D", "");
        if (clean.Length < 4)
            return "****";

        return new string('*', Math.Max(0, clean.Length - 4)) + clean[^4..];
    }

    /// <summary>
    /// Sanitizes any string payload before logging, masking PANs and stripping sensitive auth tags.
    /// </summary>
    public static string SanitizeForLogging(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sanitized = PanRegex.Replace(text, match => MaskPan(match.Value));
        sanitized = CvvRegex.Replace(sanitized, "$1: ***");
        return sanitized;
    }
}

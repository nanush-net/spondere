namespace Spondere.Core.Crypto;

/// <summary>A pairing token: one string an admin hands over that lets a client trust a server and enrol with it.</summary>
/// <remarks>
/// The format is <c>spondere://pair?addr=&lt;host:port&gt;&amp;fp=&lt;sha256-hex&gt;&amp;secret=&lt;hex&gt;</c>. It
/// carries two independent proofs, and the flow needs both: the fingerprint proves the server is the one the admin
/// named, and the secret proves the client was authorised. A fingerprint is public and a secret over an
/// unauthenticated channel proves nothing, so neither is sufficient alone.
/// </remarks>
public sealed class PairingToken
{
    private const string Scheme = "spondere://pair";

    private PairingToken(string address, string fingerprint, string secret)
    {
        Address = address;
        Fingerprint = fingerprint;
        Secret = secret;
    }

    /// <summary>The server's host and port.</summary>
    public string Address { get; }

    /// <summary>The SHA-256 fingerprint of the certificate the server presents, lower-case hex.</summary>
    public string Fingerprint { get; }

    /// <summary>The one-time secret that authorises this client.</summary>
    public string Secret { get; }

    /// <summary>Reads a pairing token from the string an admin supplied.</summary>
    /// <param name="value">The string to read.</param>
    /// <param name="token">The parsed token, when the string is one.</param>
    /// <returns>True when the string is a pairing token with all three parts present.</returns>
    public static bool TryParse(string? value, out PairingToken token)
    {
        token = null!;

        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri? uri))
            return false;

        if (!string.Equals($"{uri.Scheme}://{uri.Host}", Scheme, StringComparison.OrdinalIgnoreCase))
            return false;

        Dictionary<string, string> query = ParseQuery(uri.Query);

        if (!query.TryGetValue("addr", out string? address)
            || !query.TryGetValue("fp", out string? fingerprint)
            || !query.TryGetValue("secret", out string? secret))
            return false;

        if (string.IsNullOrEmpty(address) || string.IsNullOrEmpty(fingerprint) || string.IsNullOrEmpty(secret))
            return false;

        token = new PairingToken(address, fingerprint.ToLowerInvariant(), secret);
        return true;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = pair.IndexOf('=');

            if (separator <= 0)
                continue;

            string key = pair[..separator];
            string value = Uri.UnescapeDataString(pair[(separator + 1)..]);
            values[key] = value;
        }

        return values;
    }
}

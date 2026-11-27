namespace Spondere.Abstractions.Mcp;

/// <summary>Parses one provider's credential JSON into the standard credential shape.</summary>
/// <remarks>
/// One parser exists per supported credential format. The parser is selected by its <see cref="ParserId"/>,
/// which the server's auth configuration names. A parser reads only the JSON it is given; it does not
/// contact the provider.
/// </remarks>
public interface IMcpCredentialParser
{
    /// <summary>The identifier the auth configuration names to select this parser.</summary>
    string ParserId { get; }

    /// <summary>Parses one provider's credential JSON into the standard credential shape.</summary>
    /// <param name="rawJson">The raw credential JSON exactly as stored in the secret store. Cannot be null.</param>
    /// <returns>The parsed credential. Never null.</returns>
    McpCredential Parse(string rawJson);
}

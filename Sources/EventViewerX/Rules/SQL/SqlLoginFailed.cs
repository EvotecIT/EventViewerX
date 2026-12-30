using System.Text.RegularExpressions;

namespace EventViewerX.Rules.SQL;

/// <summary>Somebody couldn't sign in to SQL Server.</summary>
public sealed class SqlLoginFailed : SqlServerEvent {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 17806, 18452, 18456, 18470, 18486, 18487, 18488 };
    /// <inheritdoc />
    public override EventType Type => EventType.SqlLoginFailed;

    /// <summary>Refused, UntrustedDomain, Disabled, LockedOut, PasswordExpired, PasswordMustChange or HandshakeFailed.</summary>
    public string Reason;
    /// <summary>Login that was used.</summary>
    public string AccountName;
    /// <summary>Address of the client.</summary>
    public string ClientAddress;
    /// <summary>Explanation by SQL Server.</summary>
    public string Detail;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SqlLoginFailed(EventObject source) : base(source, nameof(SqlLoginFailed)) {
        Reason = source.Id switch { 17806 => "HandshakeFailed", 18452 => "UntrustedDomain", 18456 => "Refused", 18470 => "Disabled", 18486 => "LockedOut", 18487 => "PasswordExpired", 18488 => "PasswordMustChange", _ => string.Empty };
        AccountName = source.Id is 17806 or 18452 ? string.Empty : Value("NoNameA0");
        ClientAddress = ReadClient(source);
        Detail = source.Id == 18456 ? Value("NoNameA1").Trim() : source.Id == 17806 ? Value("NoNameA2").Trim() : string.Empty;
    }

    // SQL Server ends the event with [CLIENT: 192.0.2.10], whatever its language is.
    private static string ReadClient(EventObject source) =>
        source.Data.Values.Select(static value => Regex.Match(value ?? string.Empty, @"\[[^\[\]:]+:\s*(?<client>[^\]]+)\]\s*$", RegexOptions.CultureInvariant))
            .LastOrDefault(static match => match.Success)?.Groups["client"].Value.Trim() ?? string.Empty;
}

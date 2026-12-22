namespace CloneDeploy_Agent.Contracts;

public enum CredentialKind { Password, SnmpV2c, SnmpV3 }
public enum SnmpAuthentication { None, Sha256, Sha1 }
public enum SnmpPrivacy { None, Aes128 }

// Only used for one authenticated probe request. Never part of a monitor definition or inventory.
public sealed class SnmpAccess
{
    public CredentialKind Kind { get; init; }
    public string Username { get; init; } = "";
    public SnmpAuthentication Authentication { get; init; }
    public SnmpPrivacy Privacy { get; init; }
    public string Secret { get; init; } = "";
    public string PrivacySecret { get; init; } = "";
    public bool Valid() => Kind switch
    {
        CredentialKind.SnmpV2c => Secret is { Length: > 0 and <= 255 } && !string.IsNullOrWhiteSpace(Secret) &&
            Authentication == SnmpAuthentication.None && Privacy == SnmpPrivacy.None && PrivacySecret == "",
        CredentialKind.SnmpV3 => !string.IsNullOrWhiteSpace(Username) && System.Text.Encoding.UTF8.GetByteCount(Username) <= 32 &&
            Enum.IsDefined(Authentication) && Enum.IsDefined(Privacy) &&
            (Authentication == SnmpAuthentication.None ? Privacy == SnmpPrivacy.None && Secret == "" : Passphrase(Secret)) &&
            (Privacy == SnmpPrivacy.None ? PrivacySecret == "" : Passphrase(PrivacySecret)),
        _ => false
    };
    private static bool Passphrase(string s) => s is { Length: >= 8 and <= 255 } && !string.IsNullOrWhiteSpace(s);
    public override string ToString() => "[SNMP credential]";
}

public sealed record SnmpSystemInfo(string? Name, string? Description, string? ObjectId, uint? UptimeTicks,
    string? Contact, string? Location)
{
    public bool Valid() => Name is not { Length: > 255 } && Description is not { Length: > 1024 } &&
        ObjectId is not { Length: > 255 } && Contact is not { Length: > 255 } && Location is not { Length: > 255 } &&
        (UptimeTicks.HasValue || !string.IsNullOrWhiteSpace(Name) || !string.IsNullOrWhiteSpace(Description) ||
        !string.IsNullOrWhiteSpace(ObjectId));
}

namespace CloneDeploy_Server.Backend.Services;

public sealed record DashboardCertificateServerDto(int Id, string Name, DateTime? LastInventory);
public sealed record DashboardCertificateDto(string Thumbprint, string Subject, string? FriendlyName,
    string Issuer, DateTime ExpiresUtc, List<DashboardCertificateServerDto> Servers)
{
    public int ServerCount => Servers.Count;
}

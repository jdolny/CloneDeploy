using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class DashboardCertificateQueries
{
    internal static async Task<List<DashboardCertificateDto>> ReadAsync(CloneDeployDbContext db, DateTime asOf)
    {
        var cutoff = asOf.AddDays(30);
        var rows = await db.DeviceCertificates.AsNoTracking()
            .Where(x => x.Device != null && x.Device.ArchivedAtUtc == null &&
                x.Device.ProvisionStatus == DeviceProvisionStatus.Provisioned &&
                x.Device.AgentPlatform == AgentPlatform.Windows &&
                x.Device.Os != null && x.Device.Os.Caption != null &&
                x.Device.Os.Caption.ToLower().Contains("server") &&
                x.Certificate != null && x.Certificate.Store.ToLower() == "my" &&
                x.Certificate.Thumbprint != "" &&
                x.Certificate.NotAfterUtc != default && x.Certificate.NotAfterUtc <= cutoff)
            .Select(x => new
            {
                x.Certificate!.Thumbprint, x.Certificate.Subject, x.Certificate.FriendlyName,
                x.Certificate.Issuer, x.Certificate.NotAfterUtc,
                x.Device!.Id, x.Device.Name, x.Device.LastInventoryAtUtc
            }).ToListAsync();

        return rows.GroupBy(x => x.Thumbprint, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var certificate = g.OrderBy(x => x.NotAfterUtc).ThenBy(x => x.Id).First();
                return new DashboardCertificateDto(certificate.Thumbprint, certificate.Subject,
                    certificate.FriendlyName, certificate.Issuer, certificate.NotAfterUtc,
                    g.DistinctBy(x => x.Id).OrderBy(x => x.Name).ThenBy(x => x.Id)
                        .Select(x => new DashboardCertificateServerDto(x.Id, x.Name, x.LastInventoryAtUtc)).ToList());
            }).OrderBy(x => x.ExpiresUtc).ThenBy(x => x.Thumbprint).ToList();
    }
}

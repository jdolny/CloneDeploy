using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CloneDeploy_Server.Backend.Services;

/// <summary>
/// Stores protected credentials and checks whether they can be changed or deleted.
/// </summary>
public sealed class ManagedCredentialAdministration(
    ICloneDeployDbFactory dbFactory,
    ISecretProtector secretProtector,
    AuthenticationStateProvider authentication,
    IAuthorizationService authorization)
{
    public async Task<ServiceResult<List<ManagedCredentialDto>>> GetAsync(string? searchText = null, bool includeSnmp = false)
    {
        if (!await IsAdminAsync())
            return ServiceResult<List<ManagedCredentialDto>>.Fail(ErrorKeys.ManagedCredential.Forbidden);

        await using var db = await dbFactory.CreateContextAsync();
        var query = db.ManagedCredentials.AsNoTracking();
        if (includeSnmp) query = query.IgnoreQueryFilters();
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var pattern = $"%{searchText.Trim()}%";
            query = query.Where(x => EF.Functions.ILike(x.Name, pattern) || EF.Functions.ILike(x.Username, pattern));
        }

        var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new ManagedCredentialDto { Id = x.Id, Name = x.Name, Username = x.Username, Guid = x.Guid,
                Kind = x.Kind, Authentication = x.Authentication, Privacy = x.Privacy })
            .ToListAsync();
        return ServiceResult<List<ManagedCredentialDto>>.Ok(items);
    }

    public Task<ServiceResult<ManagedCredentialDto>> CreateAsync(ManagedCredentialDto input, string password, string? privacy = null) =>
        SaveAsync(input, password, privacy, true);

    public Task<ServiceResult<ManagedCredentialDto>> UpdateAsync(ManagedCredentialDto input, string? password, string? privacy = null) =>
        SaveAsync(input, password, privacy, false);

    private async Task<ServiceResult<ManagedCredentialDto>> SaveAsync(ManagedCredentialDto input, string? password,
        string? privacy, bool create)
    {
        if (!await IsAdminAsync())
            return ServiceResult<ManagedCredentialDto>.Fail(ErrorKeys.ManagedCredential.Forbidden);
        var name = input.Name?.Trim();
        var username = input.Kind == CredentialKind.SnmpV2c ? "" : input.Username?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) || input.Kind != CredentialKind.SnmpV2c && string.IsNullOrWhiteSpace(username))
            return ServiceResult<ManagedCredentialDto>.Fail(ErrorKeys.ManagedCredential.Validation, UiText.Get(LocKeys.Ui.ManagedCredentialAdministration.EnterANameAndUsername));

        await using var db = await dbFactory.CreateContextAsync();
        var all = db.ManagedCredentials.IgnoreQueryFilters();
        var entity = create ? new ManagedCredential { Kind = input.Kind, PasswordEncrypted = "" } :
            await all.SingleOrDefaultAsync(x => x.Id == input.Id);
        if (entity == null || entity.Kind != input.Kind)
            return ServiceResult<ManagedCredentialDto>.Fail(ErrorKeys.Common.NotFound, input.Id);
        if (await all.AnyAsync(x => x.Id != entity.Id && x.Name == name))
            return ServiceResult<ManagedCredentialDto>.Fail(ErrorKeys.Common.AlreadyExists, name);
        entity.Name = name;
        entity.Username = username;
        if (input.Kind == CredentialKind.Password)
        {
            if (!string.IsNullOrWhiteSpace(password)) entity.PasswordEncrypted = secretProtector.Protect(password);
            else if (create) return ServiceResult<ManagedCredentialDto>.Fail(ErrorKeys.ManagedCredential.Validation,
                UiText.Get(LocKeys.Ui.ManagedCredentialAdministration.EnterAPassword));
        }
        else
        {
            entity.Authentication = input.Authentication;
            entity.Privacy = input.Privacy;
            if (entity.Kind == CredentialKind.SnmpV3 && entity.Authentication == SnmpAuthentication.None)
                entity.SnmpSecretEncrypted = null;
            else if (!string.IsNullOrEmpty(password)) entity.SnmpSecretEncrypted = secretProtector.Protect(password);
            if (entity.Privacy == SnmpPrivacy.None) entity.PrivacySecretEncrypted = null;
            else if (!string.IsNullOrEmpty(privacy)) entity.PrivacySecretEncrypted = secretProtector.Protect(privacy);
            if (!ReadSnmp(entity, secretProtector).Valid())
                return ServiceResult<ManagedCredentialDto>.Fail("Monitoring.InvalidSnmpCredential");
        }
        if (create) db.ManagedCredentials.Add(entity);
        await db.SaveChangesAsync();
        return ServiceResult<ManagedCredentialDto>.Ok(ToDto(entity));
    }

    internal static SnmpAccess ReadSnmp(ManagedCredential entity, ISecretProtector protector) => new()
    {
        Kind = entity.Kind, Username = entity.Username, Authentication = entity.Authentication, Privacy = entity.Privacy,
        Secret = entity.SnmpSecretEncrypted == null ? "" : protector.Unprotect(entity.SnmpSecretEncrypted),
        PrivacySecret = entity.PrivacySecretEncrypted == null ? "" : protector.Unprotect(entity.PrivacySecretEncrypted)
    };

    public Task<ServiceResult> DeleteAsync(int id) => DeleteManyAsync([id]);

    public async Task<ServiceResult> DeleteManyAsync(IEnumerable<int> ids)
    {
        if (!await IsAdminAsync())
            return ServiceResult.Fail(ErrorKeys.ManagedCredential.Forbidden);

        var selected = ids.Distinct().ToArray();
        if (selected.Length == 0)
            return ServiceResult.Ok();

        await using var db = await dbFactory.CreateContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var entities = await db.ManagedCredentials.IgnoreQueryFilters().Where(x => selected.Contains(x.Id)).ToListAsync();
        if (entities.Count != selected.Length)
            return ServiceResult.Fail(ErrorKeys.Common.NotFound);
        if (await IsInUseAsync(db, selected))
            return ServiceResult.Fail(ErrorKeys.ManagedCredential.InUse);

        db.ManagedCredentials.RemoveRange(entities);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult.Ok();
    }

    private async Task<bool> IsAdminAsync()
    {
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        return (await authorization.AuthorizeAsync(user, Constants.Permissions.AdminOnly)).Succeeded;
    }

    private static async Task<bool> IsInUseAsync(CloneDeployDbContext db, int[] ids) =>
        await db.Set<NetworkTarget>().AnyAsync(n => n.ServiceCredentialId.HasValue && ids.Contains(n.ServiceCredentialId.Value)) ||
        await db.Set<NetworkTarget>().AnyAsync(n => n.SnmpCredentialId.HasValue && ids.Contains(n.SnmpCredentialId.Value)) ||
        await ImagePrepUsesCredentialsAsync(db, ids) ||
        await db.StorageProviders.AnyAsync(x => x.ManagedCredentialId.HasValue && ids.Contains(x.ManagedCredentialId.Value)) ||
        await db.LdapDirectorySettings.AnyAsync(x => ids.Contains(x.ManagedCredentialId)) ||
        await db.CommandActions.AnyAsync(x => x.ManagedCredentialId.HasValue && ids.Contains(x.ManagedCredentialId.Value)) ||
        await db.ScriptActions.AnyAsync(x => x.ManagedCredentialId.HasValue && ids.Contains(x.ManagedCredentialId.Value)) ||
        await db.DomainJoinActions.AnyAsync(x => x.ManagedCredentialId.HasValue && ids.Contains(x.ManagedCredentialId.Value)) ||
        await db.SoftwareActions.AnyAsync(x => x.ManagedCredentialId.HasValue && ids.Contains(x.ManagedCredentialId.Value));

    private static async Task<bool> ImagePrepUsesCredentialsAsync(CloneDeployDbContext db, int[] ids)
    {
        var profiles = await db.ImagePrepProfiles.AsNoTracking().Where(x => x.GeneratorJson != null).ToListAsync();
        return profiles.Any(x => x.GeneratorOptions?.CredentialIds().Any(ids.Contains) == true);
    }

    private static ManagedCredentialDto ToDto(ManagedCredential entity) =>
        new() { Id = entity.Id, Name = entity.Name, Username = entity.Username, Guid = entity.Guid,
            Kind = entity.Kind, Authentication = entity.Authentication, Privacy = entity.Privacy };

}
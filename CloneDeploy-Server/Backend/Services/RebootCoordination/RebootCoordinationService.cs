using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CloneDeploy_Server.Backend.Services;

public sealed class RebootCoordinationService(RebootCoordinationAdministration groups, ILogger<RebootCoordinationService> logger)
{
    public Task<ServiceResult<List<RebootCoordinationGroup>>> GetAsync(string? search = null) =>
        ServiceOperations.RunAsync(() => groups.GetAsync(search), logger, "RebootCoordination.Failed", MapError, nameof(GetAsync));
    public Task<ServiceResult<List<RebootCoordinationDeviceDto>>> DevicesAsync(int id) =>
        ServiceOperations.RunAsync(() => groups.DevicesAsync(id), logger, "RebootCoordination.Failed", MapError, nameof(DevicesAsync));
    public Task<ServiceResult<RebootCoordinationGroup>> SaveAsync(RebootCoordinationGroup input) =>
        ServiceOperations.RunAsync(() => groups.SaveAsync(input), logger, "RebootCoordination.Failed", MapError, nameof(SaveAsync));
    public Task<ServiceResult> ResetAsync(int id, Guid revision) =>
        ServiceOperations.RunAsync(() => groups.ResetAsync(id, revision), logger, "RebootCoordination.Failed", MapError, nameof(ResetAsync));
    public Task<ServiceResult> DeleteAsync(int id) => DeleteManyAsync([id]);
    public Task<ServiceResult> DeleteManyAsync(IEnumerable<int> ids) =>
        ServiceOperations.RunAsync(() => groups.DeleteManyAsync(ids), logger, "RebootCoordination.Failed", MapError, nameof(DeleteManyAsync));
    private static ServiceError? MapError(Exception e) => e switch
    {
        DbUpdateConcurrencyException => new("RebootCoordination.Conflict", []),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => new("RebootCoordination.Conflict", []),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } => new("RebootCoordination.InvalidMembers", []),
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } => new("RebootCoordination.Conflict", []),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } } => new("RebootCoordination.Conflict", []),
        _ => null
    };
}

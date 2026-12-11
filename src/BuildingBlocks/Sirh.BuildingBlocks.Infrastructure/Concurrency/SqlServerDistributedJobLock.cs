using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sirh.BuildingBlocks.Application.Abstractions;

namespace Sirh.BuildingBlocks.Infrastructure.Concurrency;

public sealed class SqlServerDistributedJobLock(
    IConfiguration configuration,
    ILogger<SqlServerDistributedJobLock> logger) : IDistributedJobLock
{
    public async Task<IAsyncDisposable?> TryAcquireAsync(
        string resourceName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

        if (configuration.GetValue<bool>("HealthChecks:SkipDatabase"))
        {
            return NoOpLockHandle.Instance;
        }

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return NoOpLockHandle.Instance;
        }

        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = "sp_getapplock";
            command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resourceName });
            command.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.VarChar, 32) { Value = "Exclusive" });
            command.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.VarChar, 32) { Value = "Session" });
            command.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = 0 });

            var returnParam = new SqlParameter("@Result", SqlDbType.Int)
            {
                Direction = ParameterDirection.ReturnValue
            };
            command.Parameters.Add(returnParam);

            await command.ExecuteNonQueryAsync(cancellationToken);

            var resultCode = returnParam.Value is int code ? code : -999;
            if (resultCode < 0)
            {
                logger.LogDebug(
                    "Distributed lock '{ResourceName}' was not acquired (sp_getapplock returned {ResultCode}).",
                    resourceName,
                    resultCode);
                await connection.DisposeAsync();
                return null;
            }

            return new SqlServerLockHandle(connection, resourceName, logger);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class NoOpLockHandle : IAsyncDisposable
    {
        public static readonly NoOpLockHandle Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SqlServerLockHandle(
        SqlConnection connection,
        string resourceName,
        ILogger logger) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            try
            {
                if (connection.State == ConnectionState.Open)
                {
                    await using var command = connection.CreateCommand();
                    command.CommandType = CommandType.StoredProcedure;
                    command.CommandText = "sp_releaseapplock";
                    command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resourceName });
                    command.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.VarChar, 32) { Value = "Session" });
                    await command.ExecuteNonQueryAsync(CancellationToken.None);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to explicitly release distributed lock '{ResourceName}'.", resourceName);
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}

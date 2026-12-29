using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace KKChat_API.Repositories;

/// <summary>
/// Strictly enforces Stored-Procedure-only data access via Dapper with CancellationToken support.
/// Zero inline SQL is allowed in controllers or services.
/// </summary>
public interface ISqlExecutor
{
    Task<T?> QuerySingleOrDefaultAsync<T>(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<T>> QueryAsync<T>(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default);

    Task<int> ExecuteAsync(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default);

    Task<T> ExecuteScalarAsync<T>(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default);
}

public sealed class SqlExecutor(IConfiguration configuration) : ISqlExecutor
{
    private readonly string _connectionString =
        configuration.GetConnectionString("KKChatDb")
        ?? throw new InvalidOperationException("Connection string 'KKChatDb' is not configured.");

    private SqlConnection CreateConnection() => new(_connectionString);

    public async Task<T?> QuerySingleOrDefaultAsync<T>(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        var cmd = new CommandDefinition(
            storedProcedure,
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        return await conn.QuerySingleOrDefaultAsync<T>(cmd);
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        var cmd = new CommandDefinition(
            storedProcedure,
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        var rows = await conn.QueryAsync<T>(cmd);
        return rows.AsList();
    }

    public async Task<int> ExecuteAsync(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        var cmd = new CommandDefinition(
            storedProcedure,
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        return await conn.ExecuteAsync(cmd);
    }

    public async Task<T> ExecuteScalarAsync<T>(
        string storedProcedure,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        var cmd = new CommandDefinition(
            storedProcedure,
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
        return (await conn.ExecuteScalarAsync<T>(cmd))!;
    }
}

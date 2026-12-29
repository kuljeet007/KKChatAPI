using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace KKChat_API.Database;

/// <summary>
/// Idempotent SQL script runner that creates KKChat_DB (if missing) and applies
/// Migrations -> Types -> Functions -> Procedures in strict deterministic order.
/// </summary>
public static partial class DbInitializer
{
    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoBatchRegex();

    public static async Task InitializeAsync(IConfiguration configuration, ILogger logger, CancellationToken ct = default)
    {
        var connStr = configuration.GetConnectionString("KKChatDb")
            ?? throw new InvalidOperationException("Missing ConnectionStrings:KKChatDb");

        var builder = new SqlConnectionStringBuilder(connStr);
        var dbName = builder.InitialCatalog;
        if (string.IsNullOrWhiteSpace(dbName))
            throw new InvalidOperationException("KKChatDb connection string must include Initial Catalog / Database.");

        // Ensure database exists via master
        var masterBuilder = new SqlConnectionStringBuilder(connStr) { InitialCatalog = "master" };
        await using (var masterConn = new SqlConnection(masterBuilder.ConnectionString))
        {
            await masterConn.OpenAsync(ct);
            await using var cmd = masterConn.CreateCommand();
            cmd.CommandText = $"""
                IF DB_ID(N'{dbName.Replace("'", "''")}') IS NULL
                    CREATE DATABASE [{dbName.Replace("]", "]]")}];
                """;
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        await ExecuteBatchesAsync(conn, """
            IF OBJECT_ID('dbo.SchemaMigrations', 'U') IS NULL
                CREATE TABLE dbo.SchemaMigrations (
                    ScriptName NVARCHAR(200) NOT NULL PRIMARY KEY,
                    AppliedAt  DATETIME2(3)  NOT NULL DEFAULT SYSUTCDATETIME()
                );
            """, ct);

        var dbRoot = Path.Combine(AppContext.BaseDirectory, "Database");
        if (!Directory.Exists(dbRoot))
        {
            logger.LogWarning("Database scripts folder not found at {DbRoot}", dbRoot);
            return;
        }

        // Migrations are tracked once; Types/Functions/Procedures use CREATE OR ALTER / IF TYPE_ID guards
        await ApplyFolderAsync(conn, Path.Combine(dbRoot, "Migrations"), trackOnce: true, logger, ct);
        await ApplyFolderAsync(conn, Path.Combine(dbRoot, "Types"), trackOnce: false, logger, ct);
        await ApplyFolderAsync(conn, Path.Combine(dbRoot, "Functions"), trackOnce: false, logger, ct);
        await ApplyFolderAsync(conn, Path.Combine(dbRoot, "Procedures"), trackOnce: false, logger, ct);
    }

    private static async Task ApplyFolderAsync(
        SqlConnection conn,
        string folder,
        bool trackOnce,
        ILogger logger,
        CancellationToken ct)
    {
        if (!Directory.Exists(folder)) return;

        foreach (var file in Directory.GetFiles(folder, "*.sql").OrderBy(Path.GetFileName))
        {
            var scriptName = $"{Path.GetFileName(folder)}/{Path.GetFileName(file)}";
            if (trackOnce && await IsAppliedAsync(conn, scriptName, ct))
                continue;

            var sql = await File.ReadAllTextAsync(file, ct);
            await ExecuteBatchesAsync(conn, sql, ct);

            if (trackOnce)
            {
                await using var markCmd = conn.CreateCommand();
                markCmd.CommandText = "INSERT INTO dbo.SchemaMigrations (ScriptName) VALUES (@Name);";
                markCmd.Parameters.AddWithValue("@Name", scriptName);
                await markCmd.ExecuteNonQueryAsync(ct);
            }

            logger.LogInformation("Applied SQL script: {Script}", scriptName);
        }
    }

    private static async Task<bool> IsAppliedAsync(SqlConnection conn, string scriptName, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM dbo.SchemaMigrations WHERE ScriptName = @Name;";
        cmd.Parameters.AddWithValue("@Name", scriptName);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    private static async Task ExecuteBatchesAsync(SqlConnection conn, string sql, CancellationToken ct)
    {
        foreach (var rawBatch in GoBatchRegex().Split(sql))
        {
            var batch = rawBatch.Trim();
            if (string.IsNullOrEmpty(batch)) continue;
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = batch;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}

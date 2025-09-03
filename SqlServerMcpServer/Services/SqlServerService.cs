using Microsoft.Data.SqlClient;
using SqlServerMcpServer.Models;
using System.Data;
using Dapper;
using System.Diagnostics;

namespace SqlServerMcpServer.Services;

public interface ISqlServerService
{
    Task<QueryResult> ExecuteQueryAsync(string query, string? connectionName = null, CancellationToken cancellationToken = default);
    Task<DatabaseMetadata> GetDatabaseMetadataAsync(string? connectionName = null, CancellationToken cancellationToken = default);
    Task<List<TableInfo>> GetTablesAsync(string? schemaName = null, string? connectionName = null, CancellationToken cancellationToken = default);
    Task<bool> TestConnectionAsync(string? connectionName = null, CancellationToken cancellationToken = default);
    Task<List<string>> GetDatabasesAsync(string? connectionName = null, CancellationToken cancellationToken = default);
    Task<QueryAnalysisResult> AnalyzeQueryAsync(string query, string? connectionName = null, CancellationToken cancellationToken = default);
}

public class SqlServerService : ISqlServerService
{
    private readonly ILogger<SqlServerService> _logger;
    private readonly IConfiguration _configuration;

    public SqlServerService(ILogger<SqlServerService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    private string GetConnectionString(string? connectionName = null)
    {
        connectionName ??= "DefaultConnection";
        var connectionString = _configuration.GetConnectionString(connectionName);
        if (string.IsNullOrEmpty(connectionString))
        {
            throw new InvalidOperationException($"Connection string '{connectionName}' not found in configuration.");
        }
        return connectionString;
    }

    public async Task<QueryResult> ExecuteQueryAsync(string query, string? connectionName = null, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Executing query: {Query}", query.Length > 100 ? query[..100] + "..." : query);
        
        var connectionString = GetConnectionString(connectionName);
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            
            var result = await connection.QueryAsync(query);
            var data = result.Select(row => (IDictionary<string, object?>)row)
                            .Select(dict => dict.ToDictionary(kvp => kvp.Key, kvp => kvp.Value))
                            .ToList();
            
            stopwatch.Stop();
            
            var queryResult = new QueryResult
            {
                Data = data,
                RowCount = data.Count,
                ExecutionTime = stopwatch.Elapsed,
                Message = $"Query executed successfully. {data.Count} rows returned."
            };
            
            _logger.LogInformation("Query executed successfully in {ElapsedMs}ms, returned {RowCount} rows",
                stopwatch.ElapsedMilliseconds, data.Count);
                
            return queryResult;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "Error executing query: {Query}", query);
            throw;
        }
    }

    public async Task<DatabaseMetadata> GetDatabaseMetadataAsync(string? connectionName = null, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Getting database metadata");
        
        var connectionString = GetConnectionString(connectionName);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        
        var databaseName = connection.Database;
        
        // Get tables
        var tables = await GetTablesAsync(cancellationToken: cancellationToken, connectionName: connectionName);
        
        // Get views
        const string viewsQuery = @"
            SELECT TABLE_SCHEMA + '.' + TABLE_NAME as ViewName
            FROM INFORMATION_SCHEMA.VIEWS
            ORDER BY TABLE_SCHEMA, TABLE_NAME";
        
        var views = (await connection.QueryAsync<string>(viewsQuery)).ToList();
        
        // Get stored procedures
        const string proceduresQuery = @"
            SELECT ROUTINE_SCHEMA + '.' + ROUTINE_NAME as ProcedureName
            FROM INFORMATION_SCHEMA.ROUTINES
            WHERE ROUTINE_TYPE = 'PROCEDURE'
            ORDER BY ROUTINE_SCHEMA, ROUTINE_NAME";
        
        var procedures = (await connection.QueryAsync<string>(proceduresQuery)).ToList();
        
        return new DatabaseMetadata(databaseName, tables, views, procedures);
    }

    public async Task<List<TableInfo>> GetTablesAsync(string? schemaName = null, string? connectionName = null, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Getting tables for schema: {Schema}", schemaName ?? "all");
        
        var connectionString = GetConnectionString(connectionName);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        
        var tablesQuery = @"
            SELECT
                t.TABLE_SCHEMA as [Schema],
                t.TABLE_NAME as TableName,
                '' as Description
            FROM INFORMATION_SCHEMA.TABLES t
            WHERE t.TABLE_TYPE = 'BASE TABLE'";
        
        var parameters = new DynamicParameters();
        if (!string.IsNullOrWhiteSpace(schemaName))
        {
            tablesQuery += " AND t.TABLE_SCHEMA = @SchemaName";
            parameters.Add("SchemaName", schemaName);
        }
        
        tablesQuery += " ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME";
        
        var tables = await connection.QueryAsync<TableInfo>(tablesQuery, parameters);
        var tablesList = tables.ToList();
        
        // Get columns for each table
        foreach (var table in tablesList)
        {
            table.Columns = await GetTableColumnsAsync(connection, table.Schema, table.TableName);
        }
        
        return tablesList;
    }

    private async Task<List<ColumnInfo>> GetTableColumnsAsync(SqlConnection connection, string schema, string tableName)
    {
        const string columnsQuery = @"
            SELECT 
                c.COLUMN_NAME as ColumnName,
                c.DATA_TYPE as DataType,
                CASE WHEN c.IS_NULLABLE = 'YES' THEN 1 ELSE 0 END as IsNullable,
                CASE WHEN pk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END as IsPrimaryKey,
                CASE WHEN COLUMNPROPERTY(OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsIdentity') = 1 THEN 1 ELSE 0 END as IsIdentity,
                c.COLUMN_DEFAULT as DefaultValue,
                c.CHARACTER_MAXIMUM_LENGTH as MaxLength
            FROM INFORMATION_SCHEMA.COLUMNS c
            LEFT JOIN (
                SELECT ku.TABLE_SCHEMA, ku.TABLE_NAME, ku.COLUMN_NAME
                FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS tc
                INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE ku
                    ON tc.CONSTRAINT_TYPE = 'PRIMARY KEY' 
                    AND tc.CONSTRAINT_NAME = ku.CONSTRAINT_NAME
                    AND tc.TABLE_SCHEMA = ku.TABLE_SCHEMA
                    AND tc.TABLE_NAME = ku.TABLE_NAME
            ) pk ON c.TABLE_SCHEMA = pk.TABLE_SCHEMA 
                AND c.TABLE_NAME = pk.TABLE_NAME 
                AND c.COLUMN_NAME = pk.COLUMN_NAME
            WHERE c.TABLE_SCHEMA = @Schema AND c.TABLE_NAME = @TableName
            ORDER BY c.ORDINAL_POSITION";

        var columns = await connection.QueryAsync<ColumnInfo>(columnsQuery, new { Schema = schema, TableName = tableName });
        return columns.ToList();
    }

    public async Task<bool> TestConnectionAsync(string? connectionName = null, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Testing database connection");
        
        try
        {
            var connectionString = GetConnectionString(connectionName);
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            
            // Simple test query
            await connection.QuerySingleAsync<int>("SELECT 1");
            
            _logger.LogInformation("Database connection test successful");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database connection test failed");
            return false;
        }
    }

    public async Task<List<string>> GetDatabasesAsync(string? connectionName = null, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Getting list of databases");
        
        try
        {
            var connectionString = GetConnectionString(connectionName);
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            
            const string query = @"
                SELECT name
                FROM sys.databases
                WHERE database_id > 4  -- Exclude system databases
                ORDER BY name";
            
            var databases = await connection.QueryAsync<string>(query);
            return databases.ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting database list");
            throw;
        }
    }

    public async Task<QueryAnalysisResult> AnalyzeQueryAsync(string query, string? connectionName = null, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Analyzing query: {Query}", query.Length > 100 ? query[..100] + "..." : query);
        
        try
        {
            var connectionString = GetConnectionString(connectionName);
            var result = new QueryAnalysisResult { Success = true };
            var statistics = new List<string>();
            
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            
            // Enable statistics collection
            await connection.ExecuteAsync("SET STATISTICS IO ON; SET STATISTICS TIME ON;", cancellationToken);
            
            // Capture execution plan
            await connection.ExecuteAsync("SET SHOWPLAN_XML ON;", cancellationToken);
            
            try
            {
                // Get the execution plan
                var planResult = await connection.QueryFirstOrDefaultAsync<string>(query, cancellationToken);
                result.ExecutionPlan = planResult;
                
                // Reset and execute the actual query
                await connection.ExecuteAsync("SET SHOWPLAN_XML OFF;", cancellationToken);
                
                var stopwatch = Stopwatch.StartNew();
                var data = await connection.QueryAsync(query, cancellationToken);
                stopwatch.Stop();
                
                var convertedData = data.Select(row => (IDictionary<string, object?>)row)
                                      .Select(dict => dict.ToDictionary(kvp => kvp.Key, kvp => kvp.Value))
                                      .ToList();
                
                result.QueryResult = new QueryResult
                {
                    Data = convertedData,
                    RowCount = convertedData.Count,
                    ExecutionTime = stopwatch.Elapsed,
                    Message = $"Query executed successfully. {convertedData.Count} rows returned."
                };
                
                result.Message = "Query analysis completed successfully";
            }
            catch (Exception queryEx)
            {
                // If plan capture fails, just execute the query normally
                await connection.ExecuteAsync("SET SHOWPLAN_XML OFF;", cancellationToken);
                
                var stopwatch = Stopwatch.StartNew();
                var data = await connection.QueryAsync(query, cancellationToken);
                stopwatch.Stop();
                
                var convertedData = data.Select(row => (IDictionary<string, object?>)row)
                                      .Select(dict => dict.ToDictionary(kvp => kvp.Key, kvp => kvp.Value))
                                      .ToList();
                
                result.QueryResult = new QueryResult
                {
                    Data = convertedData,
                    RowCount = convertedData.Count,
                    ExecutionTime = stopwatch.Elapsed,
                    Message = $"Query executed successfully. {convertedData.Count} rows returned."
                };
                
                result.Message = $"Query executed (plan capture failed: {queryEx.Message})";
            }
            
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error analyzing query");
            return new QueryAnalysisResult
            {
                Success = false,
                Error = ex.Message,
                Message = "Failed to analyze query"
            };
        }
    }
}
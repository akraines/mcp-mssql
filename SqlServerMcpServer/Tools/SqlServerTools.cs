using ModelContextProtocol.Server;
using SqlServerMcpServer.Models;
using SqlServerMcpServer.Services;
using System.ComponentModel;
using System.Text.Json;

namespace SqlServerMcpServer.Tools;

[McpServerToolType]
public static class SqlServerTools
{
    [McpServerTool]
    [Description("Lists all tables in the SQL Server database")]
    public static async Task<string> ListTables(
        ISqlServerService sqlService,
        [Description("Schema name to filter tables (optional)")] string? schema = null,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var tables = await sqlService.GetTablesAsync(schema, connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                data = tables.Select(t => new
                {
                    schema = t.Schema,
                    tableName = t.TableName,
                    columnCount = t.Columns.Count,
                    columns = t.Columns.Select(c => new
                    {
                        name = c.ColumnName,
                        dataType = c.DataType,
                        isNullable = c.IsNullable,
                        isPrimaryKey = c.IsPrimaryKey,
                        isIdentity = c.IsIdentity
                    })
                }),
                message = $"Found {tables.Count} tables"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to retrieve tables"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Executes SQL queries against SQL Database to read data")]
    public static async Task<string> ReadData(
        ISqlServerService sqlService,
        [Description("SQL query to execute")] string sql,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var queryResult = await sqlService.ExecuteQueryAsync(sql, connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                data = queryResult.Data,
                rowCount = queryResult.RowCount,
                executionTimeMs = queryResult.ExecutionTime.TotalMilliseconds,
                message = queryResult.Message
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to execute query"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Updates data in a table in the SQL Database. Expects a valid INSERT SQL statement as input")]
    public static async Task<string> InsertData(
        ISqlServerService sqlService,
        [Description("INSERT SQL statement")] string sql,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var queryResult = await sqlService.ExecuteQueryAsync(sql, connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                affectedRows = queryResult.RowCount,
                executionTimeMs = queryResult.ExecutionTime.TotalMilliseconds,
                message = "INSERT operation completed successfully"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to execute INSERT statement"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Updates data in a table in the SQL Database. Expects a valid UPDATE SQL statement as input")]
    public static async Task<string> UpdateData(
        ISqlServerService sqlService,
        [Description("UPDATE SQL statement")] string sql,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var queryResult = await sqlService.ExecuteQueryAsync(sql, connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                affectedRows = queryResult.RowCount,
                executionTimeMs = queryResult.ExecutionTime.TotalMilliseconds,
                message = "UPDATE operation completed successfully"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to execute UPDATE statement"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Returns table schema information including columns, data types, and constraints")]
    public static async Task<string> DescribeTable(
        ISqlServerService sqlService,
        [Description("Name of table to describe")] string name,
        [Description("Schema name (optional, defaults to dbo)")] string schema = "dbo",
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var tables = await sqlService.GetTablesAsync(schema, connectionName, cancellationToken);
            var table = tables.FirstOrDefault(t => t.TableName.Equals(name, StringComparison.OrdinalIgnoreCase));
            
            if (table == null)
            {
                var notFound = new
                {
                    success = false,
                    message = $"Table '{schema}.{name}' not found"
                };
                return JsonSerializer.Serialize(notFound, new JsonSerializerOptions { WriteIndented = true });
            }
            
            var result = new
            {
                success = true,
                data = new
                {
                    schema = table.Schema,
                    tableName = table.TableName,
                    columns = table.Columns.Select(c => new
                    {
                        name = c.ColumnName,
                        dataType = c.DataType,
                        maxLength = c.MaxLength,
                        isNullable = c.IsNullable,
                        isPrimaryKey = c.IsPrimaryKey,
                        isIdentity = c.IsIdentity,
                        defaultValue = c.DefaultValue
                    })
                },
                message = $"Table '{schema}.{name}' described successfully"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = $"Failed to describe table '{schema}.{name}'"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Creates a new table in the SQL Database. Expects a valid CREATE TABLE SQL statement as input")]
    public static async Task<string> CreateTable(
        ISqlServerService sqlService,
        [Description("CREATE TABLE SQL statement")] string sql,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var queryResult = await sqlService.ExecuteQueryAsync(sql, connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                executionTimeMs = queryResult.ExecutionTime.TotalMilliseconds,
                message = "CREATE TABLE operation completed successfully"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to execute CREATE TABLE statement"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Drops a table in the SQL Database. Expects a valid DROP TABLE SQL statement as input")]
    public static async Task<string> DropTable(
        ISqlServerService sqlService,
        [Description("DROP TABLE SQL statement")] string sql,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var queryResult = await sqlService.ExecuteQueryAsync(sql, connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                executionTimeMs = queryResult.ExecutionTime.TotalMilliseconds,
                message = "DROP TABLE operation completed successfully"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to execute DROP TABLE statement"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Tests database connection and returns connection status")]
    public static async Task<string> TestConnection(
        ISqlServerService sqlService,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var isConnected = await sqlService.TestConnectionAsync(connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                connected = isConnected,
                message = isConnected ? "Connection successful" : "Connection failed"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                connected = false,
                error = ex.Message,
                message = "Connection test failed"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Gets comprehensive database metadata including tables, views, and stored procedures")]
    public static async Task<string> GetDatabaseMetadata(
        ISqlServerService sqlService,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var metadata = await sqlService.GetDatabaseMetadataAsync(connectionName, cancellationToken);
            
            var result = new
            {
                success = true,
                data = new
                {
                    databaseName = metadata.DatabaseName,
                    tables = metadata.Tables.Select(t => new
                    {
                        schema = t.Schema,
                        name = t.TableName,
                        columnCount = t.Columns.Count
                    }),
                    views = metadata.Views,
                    storedProcedures = metadata.StoredProcedures,
                    summary = new
                    {
                        tableCount = metadata.Tables.Count,
                        viewCount = metadata.Views.Count,
                        procedureCount = metadata.StoredProcedures.Count
                    }
                },
                message = $"Retrieved metadata for database '{metadata.DatabaseName}'"
            };
            
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to retrieve database metadata"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }

    [McpServerTool]
    [Description("Executes a SQL query and captures its execution plan and statistics")]
    public static async Task<string> AnalyzeQuery(
        ISqlServerService sqlService,
        [Description("SQL query to analyze")] string sql,
        [Description("Connection name (optional, defaults to DefaultConnection)")] string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await sqlService.AnalyzeQueryAsync(sql, connectionName, cancellationToken);
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            var error = new
            {
                success = false,
                error = ex.Message,
                message = "Failed to analyze query"
            };
            return JsonSerializer.Serialize(error, new JsonSerializerOptions { WriteIndented = true });
        }
    }
}
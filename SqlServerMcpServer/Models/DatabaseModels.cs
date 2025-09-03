using System.ComponentModel;

namespace SqlServerMcpServer.Models;

public class ConnectionInfo
{
    public required string Name { get; set; }
    public required string ConnectionString { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TableInfo
{
    public required string TableName { get; set; }
    public required string Schema { get; set; }
    public string? Description { get; set; }
    public List<ColumnInfo> Columns { get; set; } = new();
}

public class ColumnInfo
{
    public required string ColumnName { get; set; }
    public required string DataType { get; set; }
    public bool IsNullable { get; set; }
    public bool IsPrimaryKey { get; set; }
    public bool IsIdentity { get; set; }
    public string? DefaultValue { get; set; }
    public int? MaxLength { get; set; }
}

public class QueryResult
{
    public List<Dictionary<string, object?>> Data { get; set; } = new();
    public int RowCount { get; set; }
    public TimeSpan ExecutionTime { get; set; }
    public string? Message { get; set; }
}

public record DatabaseMetadata(
    string DatabaseName,
    List<TableInfo> Tables,
    List<string> Views,
    List<string> StoredProcedures
);

public class QueryAnalysisResult
{
    public bool Success { get; set; }
    public QueryResult QueryResult { get; set; } = new();
    public string? ExecutionPlan { get; set; }
    public List<string> Statistics { get; set; } = [];
    public string? Message { get; set; }
    public string? Error { get; set; }
}
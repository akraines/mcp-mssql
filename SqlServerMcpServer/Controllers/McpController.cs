using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol.Protocol;
using SqlServerMcpServer.Services;
using SqlServerMcpServer.Tools;
using System.Text.Json;

namespace SqlServerMcpServer.Controllers;

[ApiController]
[Route("mcp")]
public class McpController : ControllerBase
{
    private readonly ISqlServerService _sqlService;
    private readonly ILogger<McpController> _logger;

    public McpController(ISqlServerService sqlService, ILogger<McpController> logger)
    {
        _sqlService = sqlService;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> HandleMcpRequest([FromBody] JsonElement request)
    {
        try
        {
            _logger.LogInformation("Received MCP request: {RequestId}", 
                request.TryGetProperty("id", out var id) ? id.ToString() : "unknown");

            if (!request.TryGetProperty("method", out var methodProperty))
            {
                return BadRequest(CreateErrorResponse("missing_method", "Method is required"));
            }

            var method = methodProperty.GetString();
            var requestId = request.TryGetProperty("id", out var idProp) ? idProp.ToString() : null;

            return method switch
            {
                "tools/list" => Ok(await HandleListTools(requestId)),
                "tools/call" => Ok(await HandleToolCall(request, requestId)),
                "initialize" => Ok(HandleInitialize(requestId)),
                "notifications/initialized" => Ok(HandleNotificationInitialized(requestId)),
                _ => BadRequest(CreateErrorResponse("method_not_found", $"Unknown method: {method}", requestId))
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling MCP request");
            return StatusCode(500, CreateErrorResponse("internal_error", ex.Message));
        }
    }

    [HttpGet("sse")]
    public async Task HandleServerSentEvents()
    {
        Response.Headers.Append("Content-Type", "text/event-stream");
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("Connection", "keep-alive");
        Response.Headers.Append("Access-Control-Allow-Origin", "*");

        _logger.LogInformation("Starting Server-Sent Events stream");

        try
        {
            // Send initial connection message
            await WriteSSEEvent("connected", new { status = "connected", timestamp = DateTime.UtcNow });

            // Keep connection alive
            var cancellationToken = HttpContext.RequestAborted;
            while (!cancellationToken.IsCancellationRequested)
            {
                await WriteSSEEvent("heartbeat", new { timestamp = DateTime.UtcNow });
                await Task.Delay(30000, cancellationToken); // Send heartbeat every 30 seconds
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("SSE connection cancelled");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SSE stream");
        }
    }

    private async Task WriteSSEEvent(string eventType, object data)
    {
        var json = JsonSerializer.Serialize(data);
        await Response.WriteAsync($"event: {eventType}\n");
        await Response.WriteAsync($"data: {json}\n\n");
        await Response.Body.FlushAsync();
    }

    private async Task<object> HandleListTools(string? requestId)
    {
        var tools = new object[]
        {
            new
            {
                name = "ListTables",
                description = "Lists all tables in the SQL Server database",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        schema = new { type = "string", description = "Schema name to filter tables (optional)" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new string[] { }
                }
            },
            new
            {
                name = "ReadData",
                description = "Executes SQL queries against SQL Database to read data",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        sql = new { type = "string", description = "SQL query to execute" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "sql" }
                }
            },
            new
            {
                name = "InsertData",
                description = "Updates data in a table using INSERT SQL statement",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        sql = new { type = "string", description = "INSERT SQL statement" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "sql" }
                }
            },
            new
            {
                name = "UpdateData",
                description = "Updates data in a table using UPDATE SQL statement",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        sql = new { type = "string", description = "UPDATE SQL statement" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "sql" }
                }
            },
            new
            {
                name = "DescribeTable",
                description = "Returns table schema information",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        name = new { type = "string", description = "Name of table to describe" },
                        schema = new { type = "string", description = "Schema name (optional, defaults to dbo)" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "name" }
                }
            },
            new
            {
                name = "CreateTable",
                description = "Creates a new table using CREATE TABLE SQL statement",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        sql = new { type = "string", description = "CREATE TABLE SQL statement" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "sql" }
                }
            },
            new
            {
                name = "DropTable",
                description = "Drops a table using DROP TABLE SQL statement",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        sql = new { type = "string", description = "DROP TABLE SQL statement" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "sql" }
                }
            },
            new
            {
                name = "TestConnection",
                description = "Tests database connection and returns status",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new string[] { }
                }
            },
            new
            {
                name = "GetDatabaseMetadata",
                description = "Gets comprehensive database metadata",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new string[] { }
                }
            },
            new
            {
                name = "AnalyzeQuery",
                description = "Executes a SQL query and captures its execution plan and statistics",
                inputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        sql = new { type = "string", description = "SQL query to analyze" },
                        connectionName = new { type = "string", description = "Connection name (optional, defaults to DefaultConnection)" }
                    },
                    required = new[] { "sql" }
                }
            }
        };

        return new
        {
            jsonrpc = "2.0",
            id = requestId,
            result = new { tools }
        };
    }

    private async Task<object> HandleToolCall(JsonElement request, string? requestId)
    {
        if (!request.TryGetProperty("params", out var paramsElement))
        {
            return CreateErrorResponse("missing_params", "Parameters are required for tool calls", requestId);
        }

        if (!paramsElement.TryGetProperty("name", out var nameElement))
        {
            return CreateErrorResponse("missing_tool_name", "Tool name is required", requestId);
        }

        var toolName = nameElement.GetString();
        var arguments = paramsElement.TryGetProperty("arguments", out var argsElement) ? argsElement : new JsonElement();

        try
        {
            var result = toolName switch
            {
                "ListTables" => await CallListTables(arguments),
                "ReadData" => await CallReadData(arguments),
                "InsertData" => await CallInsertData(arguments),
                "UpdateData" => await CallUpdateData(arguments),
                "DescribeTable" => await CallDescribeTable(arguments),
                "CreateTable" => await CallCreateTable(arguments),
                "DropTable" => await CallDropTable(arguments),
                "TestConnection" => await CallTestConnection(arguments),
                "GetDatabaseMetadata" => await CallGetDatabaseMetadata(arguments),
                "AnalyzeQuery" => await CallAnalyzeQuery(arguments),
                _ => throw new InvalidOperationException($"Unknown tool: {toolName}")
            };

            return new
            {
                jsonrpc = "2.0",
                id = requestId,
                result = new
                {
                    content = new[]
                    {
                        new
                        {
                            type = "text",
                            text = result
                        }
                    }
                }
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calling tool {ToolName}", toolName);
            return CreateErrorResponse("tool_error", $"Tool '{toolName}' failed: {ex.Message}", requestId);
        }
    }

    private object HandleInitialize(string? requestId)
    {
        return new
        {
            jsonrpc = "2.0",
            id = requestId,
            result = new
            {
                protocolVersion = "2024-11-05",
                capabilities = new
                {
                    tools = new { },
                    logging = new { }
                },
                serverInfo = new
                {
                    name = "sql-server-mcp",
                    version = "1.0.0"
                }
            }
        };
    }

    private object HandleNotificationInitialized(string? requestId)
    {
        _logger.LogInformation("Client initialization notification received");
        
        // Notification doesn't require a response, but we'll return an empty success response
        return new
        {
            jsonrpc = "2.0",
            id = requestId,
            result = new { }
        };
    }

    // Tool implementation methods
    private async Task<string> CallListTables(JsonElement arguments)
    {
        var schema = GetOptionalStringArgument(arguments, "schema");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.ListTables(_sqlService, schema, connectionName);
    }

    private async Task<string> CallReadData(JsonElement arguments)
    {
        var sql = GetRequiredStringArgument(arguments, "sql");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.ReadData(_sqlService, sql, connectionName);
    }

    private async Task<string> CallInsertData(JsonElement arguments)
    {
        var sql = GetRequiredStringArgument(arguments, "sql");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.InsertData(_sqlService, sql, connectionName);
    }

    private async Task<string> CallUpdateData(JsonElement arguments)
    {
        var sql = GetRequiredStringArgument(arguments, "sql");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.UpdateData(_sqlService, sql, connectionName);
    }

    private async Task<string> CallDescribeTable(JsonElement arguments)
    {
        var name = GetRequiredStringArgument(arguments, "name");
        var schema = GetOptionalStringArgument(arguments, "schema") ?? "dbo";
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.DescribeTable(_sqlService, name, schema, connectionName);
    }

    private async Task<string> CallCreateTable(JsonElement arguments)
    {
        var sql = GetRequiredStringArgument(arguments, "sql");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.CreateTable(_sqlService, sql, connectionName);
    }

    private async Task<string> CallDropTable(JsonElement arguments)
    {
        var sql = GetRequiredStringArgument(arguments, "sql");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.DropTable(_sqlService, sql, connectionName);
    }

    private async Task<string> CallTestConnection(JsonElement arguments)
    {
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.TestConnection(_sqlService, connectionName);
    }

    private async Task<string> CallGetDatabaseMetadata(JsonElement arguments)
    {
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.GetDatabaseMetadata(_sqlService, connectionName);
    }

    private async Task<string> CallAnalyzeQuery(JsonElement arguments)
    {
        var sql = GetRequiredStringArgument(arguments, "sql");
        var connectionName = GetOptionalStringArgument(arguments, "connectionName");
        return await SqlServerTools.AnalyzeQuery(_sqlService, sql, connectionName);
    }

    // Helper methods
    private static string GetRequiredStringArgument(JsonElement arguments, string name)
    {
        if (!arguments.TryGetProperty(name, out var element))
        {
            throw new ArgumentException($"Required argument '{name}' is missing");
        }
        return element.GetString() ?? throw new ArgumentException($"Argument '{name}' cannot be null");
    }

    private static string? GetOptionalStringArgument(JsonElement arguments, string name)
    {
        return arguments.TryGetProperty(name, out var element) ? element.GetString() : null;
    }

    private static object CreateErrorResponse(string code, string message, string? requestId = null)
    {
        return new
        {
            jsonrpc = "2.0",
            id = requestId,
            error = new
            {
                code = -32000,
                message,
                data = new { code }
            }
        };
    }
}
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using SqlServerMcpServer.Services;

var builder = WebApplication.CreateBuilder(args);

// Configure logging to stderr for MCP compatibility
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

// Add services
builder.Services.AddScoped<ISqlServerService, SqlServerService>();

// Add controllers for HTTP transport
builder.Services.AddControllers();

// Add CORS for cross-origin requests
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Add MCP server with stdio transport for traditional MCP usage
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseCors();
app.UseRouting();
app.MapControllers();

// Health check endpoint
app.MapGet("/health", () => new
{
    status = "healthy",
    timestamp = DateTime.UtcNow,
    server = "sql-server-mcp",
    version = "1.0.0"
});

// Root endpoint with server information
app.MapGet("/", () => new
{
    server = "SQL Server MCP Server",
    version = "1.0.0",
    description = "Model Context Protocol server for SQL Server database operations with HTTP streaming support",
    transports = new
    {
        stdio = "Use 'dotnet run' for stdio transport (traditional MCP)",
        http = "Use HTTP POST to /mcp for JSON-RPC calls",
        sse = "Use GET /mcp/sse for Server-Sent Events streaming"
    },
    endpoints = new
    {
        mcp = "/mcp",
        sse = "/mcp/sse",
        health = "/health"
    },
    tools = new[]
    {
        "ListTables - Lists all tables in the SQL Server database",
        "ReadData - Executes SQL queries against SQL Database to read data", 
        "InsertData - Updates data in a table using INSERT SQL statement",
        "UpdateData - Updates data in a table using UPDATE SQL statement",
        "DescribeTable - Returns table schema information",
        "CreateTable - Creates a new table using CREATE TABLE SQL statement",
        "DropTable - Drops a table using DROP TABLE SQL statement",
        "TestConnection - Tests database connection and returns status",
        "GetDatabaseMetadata - Gets comprehensive database metadata"
    }
});

// Check if running in HTTP mode or stdio mode
var httpMode = args.Contains("--http") || Environment.GetEnvironmentVariable("MCP_HTTP_MODE") == "true";

if (httpMode)
{
    app.Logger.LogInformation("Starting SQL Server MCP Server in HTTP mode");
    app.Logger.LogInformation("HTTP endpoints will be available at: {Urls}", string.Join(", ", app.Urls));
    app.Run();
}
else
{
    app.Logger.LogInformation("Starting SQL Server MCP Server in stdio mode");
    // Use the built-in MCP server with stdio transport
    var host = Host.CreateDefaultBuilder(args)
        .ConfigureServices(services =>
        {
            services.AddScoped<ISqlServerService, SqlServerService>();
            services.AddMcpServer()
                   .WithStdioServerTransport()
                   .WithToolsFromAssembly();
        })
        .ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace;
            });
        })
        .Build();
        
    Console.Error.WriteLine("SQL Server MCP Server starting in stdio mode...");
    await host.RunAsync();
}

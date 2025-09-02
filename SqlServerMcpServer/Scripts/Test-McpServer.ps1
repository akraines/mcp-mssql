#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Tests the SQL Server MCP Server HTTP endpoints

.DESCRIPTION
    This script tests various MCP server endpoints using HTTP requests.
    It can test both the basic server functionality and SQL Server operations.

.PARAMETER ServerUrl
    The base URL of the MCP server (default: http://localhost:5000)

.PARAMETER ConnectionString  
    SQL Server connection string for database tests

.PARAMETER SkipDatabaseTests
    Skip tests that require a database connection

.EXAMPLE
    ./Test-McpServer.ps1
    
.EXAMPLE
    ./Test-McpServer.ps1 -ConnectionString "Server=localhost;Database=master;Integrated Security=true;TrustServerCertificate=true;"
#>

param(
    [string]$ServerUrl = "http://localhost:5000",
    [string]$ConnectionString = "Server=localhost;Database=master;Integrated Security=true;TrustServerCertificate=true;",
    [switch]$SkipDatabaseTests
)

$ErrorActionPreference = "Stop"

function Write-TestHeader {
    param([string]$Title)
    Write-Host "`n" -NoNewline
    Write-Host "=" * 60 -ForegroundColor Cyan
    Write-Host " $Title" -ForegroundColor Yellow
    Write-Host "=" * 60 -ForegroundColor Cyan
}

function Write-TestResult {
    param([string]$Test, [bool]$Success, [string]$Details = "")
    $status = if ($Success) { "PASS" } else { "FAIL" }
    $color = if ($Success) { "Green" } else { "Red" }
    
    Write-Host "[$status]" -ForegroundColor $color -NoNewline
    Write-Host " $Test" -ForegroundColor White
    if ($Details) {
        Write-Host "       $Details" -ForegroundColor Gray
    }
}

function Invoke-McpRequest {
    param(
        [string]$Url,
        [hashtable]$Body
    )
    
    try {
        $jsonBody = $Body | ConvertTo-Json -Depth 10
        $response = Invoke-RestMethod -Uri $Url -Method POST -Body $jsonBody -ContentType "application/json" -TimeoutSec 30
        return @{ Success = $true; Data = $response; Error = $null }
    }
    catch {
        return @{ Success = $false; Data = $null; Error = $_.Exception.Message }
    }
}

# Test 1: Server Health Check
Write-TestHeader "Server Health Check"

try {
    $healthResponse = Invoke-RestMethod -Uri "$ServerUrl/health" -Method GET -TimeoutSec 10
    Write-TestResult "Health endpoint accessible" $true "Status: $($healthResponse.status)"
    Write-TestResult "Server info present" ($healthResponse.server -ne $null) "Server: $($healthResponse.server)"
} catch {
    Write-TestResult "Health endpoint accessible" $false $_.Exception.Message
    Write-Host "Cannot continue tests - server may not be running" -ForegroundColor Red
    Write-Host "Start the server with: dotnet run -- --http" -ForegroundColor Yellow
    exit 1
}

# Test 2: Server Info Endpoint
Write-TestHeader "Server Information"

try {
    $infoResponse = Invoke-RestMethod -Uri "$ServerUrl/" -Method GET -TimeoutSec 10
    Write-TestResult "Root endpoint accessible" $true
    Write-TestResult "Server description present" ($infoResponse.description -ne $null)
    Write-TestResult "Tools information present" ($infoResponse.tools -ne $null) "Tools: $($infoResponse.tools.Count)"
    Write-TestResult "Endpoints information present" ($infoResponse.endpoints -ne $null)
} catch {
    Write-TestResult "Root endpoint accessible" $false $_.Exception.Message
}

# Test 3: MCP Protocol - Initialize
Write-TestHeader "MCP Protocol Tests"

$initRequest = @{
    jsonrpc = "2.0"
    id = "test-init"
    method = "initialize"
    params = @{
        protocolVersion = "2024-11-05"
        capabilities = @{}
        clientInfo = @{
            name = "test-client"
            version = "1.0.0"
        }
    }
}

$initResult = Invoke-McpRequest -Url "$ServerUrl/mcp" -Body $initRequest
Write-TestResult "Initialize request" $initResult.Success $initResult.Error

if ($initResult.Success) {
    $capabilities = $initResult.Data.result.capabilities
    Write-TestResult "Server capabilities returned" ($capabilities -ne $null)
    Write-TestResult "Protocol version supported" ($initResult.Data.result.protocolVersion -ne $null)
}

# Test 4: Tools List
Write-TestHeader "Tools Discovery"

$toolsRequest = @{
    jsonrpc = "2.0"
    id = "test-tools"
    method = "tools/list"
    params = @{}
}

$toolsResult = Invoke-McpRequest -Url "$ServerUrl/mcp" -Body $toolsRequest
Write-TestResult "Tools list request" $toolsResult.Success $toolsResult.Error

if ($toolsResult.Success) {
    $tools = $toolsResult.Data.result.tools
    Write-TestResult "Tools array returned" ($tools -ne $null)
    Write-TestResult "Tools count > 0" ($tools.Count -gt 0) "Found: $($tools.Count) tools"
    
    $expectedTools = @("ListTables", "ReadData", "InsertData", "UpdateData", "DescribeTable", "CreateTable", "DropTable", "TestConnection", "GetDatabaseMetadata")
    foreach ($expectedTool in $expectedTools) {
        $found = $tools | Where-Object { $_.name -eq $expectedTool }
        Write-TestResult "Tool '$expectedTool' available" ($found -ne $null)
    }
}

# Test 5: Database Tests (if not skipped)
if (-not $SkipDatabaseTests -and $ConnectionString) {
    Write-TestHeader "Database Connection Tests"
    
    # Test connection
    $testConnRequest = @{
        jsonrpc = "2.0"
        id = "test-conn"
        method = "tools/call"
        params = @{
            name = "TestConnection"
            arguments = @{
                connectionString = $ConnectionString
            }
        }
    }
    
    $connResult = Invoke-McpRequest -Url "$ServerUrl/mcp" -Body $testConnRequest
    Write-TestResult "Database connection test" $connResult.Success $connResult.Error
    
    if ($connResult.Success) {
        $connData = $connResult.Data.result.content[0].text | ConvertFrom-Json
        Write-TestResult "Connection successful" $connData.success $connData.message
        
        if ($connData.success) {
            # Test query execution
            Write-TestHeader "Query Execution Tests"
            
            $queryRequest = @{
                jsonrpc = "2.0"
                id = "test-query"
                method = "tools/call"
                params = @{
                    name = "ReadData"
                    arguments = @{
                        connectionString = $ConnectionString
                        sql = "SELECT @@VERSION as ServerVersion, GETDATE() as CurrentTime"
                    }
                }
            }
            
            $queryResult = Invoke-McpRequest -Url "$ServerUrl/mcp" -Body $queryRequest
            Write-TestResult "Simple query execution" $queryResult.Success $queryResult.Error
            
            if ($queryResult.Success) {
                $queryData = $queryResult.Data.result.content[0].text | ConvertFrom-Json
                Write-TestResult "Query returned data" $queryData.success
                Write-TestResult "Row count > 0" ($queryData.rowCount -gt 0) "Rows: $($queryData.rowCount)"
            }
            
            # Test metadata retrieval
            Write-TestHeader "Metadata Tests"
            
            $metaRequest = @{
                jsonrpc = "2.0"
                id = "test-meta"
                method = "tools/call"
                params = @{
                    name = "GetDatabaseMetadata"
                    arguments = @{
                        connectionString = $ConnectionString
                    }
                }
            }
            
            $metaResult = Invoke-McpRequest -Url "$ServerUrl/mcp" -Body $metaRequest
            Write-TestResult "Database metadata retrieval" $metaResult.Success $metaResult.Error
            
            if ($metaResult.Success) {
                $metaData = $metaResult.Data.result.content[0].text | ConvertFrom-Json
                Write-TestResult "Metadata retrieval successful" $metaData.success
                if ($metaData.success) {
                    Write-TestResult "Database name present" ($metaData.data.databaseName -ne $null) "Database: $($metaData.data.databaseName)"
                    Write-TestResult "Tables information present" ($metaData.data.tables -ne $null)
                    Write-TestResult "Summary information present" ($metaData.data.summary -ne $null)
                }
            }
        }
    }
} else {
    Write-TestHeader "Database Tests"
    Write-Host "[SKIP] Database tests skipped (use -SkipDatabaseTests to disable or provide -ConnectionString)" -ForegroundColor Yellow
}

# Test 6: Error Handling
Write-TestHeader "Error Handling Tests"

$invalidRequest = @{
    jsonrpc = "2.0"
    id = "test-error"
    method = "tools/call"
    params = @{
        name = "NonExistentTool"
        arguments = @{}
    }
}

$errorResult = Invoke-McpRequest -Url "$ServerUrl/mcp" -Body $invalidRequest
Write-TestResult "Invalid tool request returns error" (-not $errorResult.Success -or $errorResult.Data.error -ne $null)

if ($errorResult.Success -and $errorResult.Data.error) {
    Write-TestResult "Error response properly formatted" ($errorResult.Data.error.message -ne $null) "Message: $($errorResult.Data.error.message)"
}

# Test 7: Server-Sent Events
Write-TestHeader "Server-Sent Events Test"

try {
    # Quick test to see if SSE endpoint is accessible (we'll just check if it responds)
    $sseTest = Invoke-WebRequest -Uri "$ServerUrl/mcp/sse" -Method GET -TimeoutSec 5 -MaximumRedirection 0 -ErrorAction SilentlyContinue
    Write-TestResult "SSE endpoint accessible" ($sseTest.StatusCode -eq 200 -or $sseTest.StatusCode -eq 0) "Content-Type: $($sseTest.Headers.'Content-Type')"
} catch {
    # This is expected to timeout, but we want to see if the endpoint exists
    if ($_.Exception.Message -like "*timeout*" -or $_.Exception.Message -like "*operation was canceled*") {
        Write-TestResult "SSE endpoint accessible" $true "Endpoint responds (connection test)"
    } else {
        Write-TestResult "SSE endpoint accessible" $false $_.Exception.Message
    }
}

# Summary
Write-TestHeader "Test Summary"

Write-Host "Tests completed. Check results above for any failures." -ForegroundColor Green
Write-Host "`nTo run database tests, ensure SQL Server is accessible and run:" -ForegroundColor Yellow
Write-Host "./Test-McpServer.ps1 -ConnectionString `"Your-Connection-String-Here`"" -ForegroundColor Yellow

Write-Host "`nTo test with a running server:" -ForegroundColor Yellow
Write-Host "1. Start server: dotnet run -- --http" -ForegroundColor Yellow
Write-Host "2. Run tests: ./Test-McpServer.ps1" -ForegroundColor Yellow
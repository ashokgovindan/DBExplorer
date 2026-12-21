param(
    [string]$OutputRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) "SampleDatabases")
)

$ErrorActionPreference = "Stop"

# Ensure OutputRoot exists
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

function New-AccdbFile {
    param([string]$FilePath)

    $dir = Split-Path -Parent $FilePath
    if (-not (Test-Path $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    if (Test-Path $FilePath) {
        Remove-Item $FilePath -Force
    }

    $catalog = New-Object -ComObject ADOX.Catalog
    try {
        $connStr = "Provider=Microsoft.ACE.OLEDB.16.0;Data Source=$FilePath;"
        $catalog.Create($connStr) | Out-Null
        if ($catalog.ActiveConnection) {
            $catalog.ActiveConnection.Close()
        }
    }
    finally {
        [System.Runtime.InteropServices.Marshal]::ReleaseComObject($catalog) | Out-Null
        [GC]::Collect()
        [GC]::WaitForPendingFinalizers()
    }
}

function Invoke-OleDbNonQuery {
    param(
        [System.Data.OleDb.OleDbConnection]$Connection,
        [string]$Sql,
        [hashtable]$Parameters = @{}
    )

    $cmd = $Connection.CreateCommand()
    $cmd.CommandText = $Sql
    foreach ($key in $Parameters.Keys) {
        $val = $Parameters[$key]
        if ($null -eq $val) {
            $param = $cmd.Parameters.Add($key, [System.Data.OleDb.OleDbType]::VarWChar)
            $param.Value = [DBNull]::Value
        }
        elseif ($val -is [DateTime]) {
            $param = $cmd.Parameters.Add($key, [System.Data.OleDb.OleDbType]::Date)
            $param.Value = $val
        }
        elseif ($val -is [int]) {
            $param = $cmd.Parameters.Add($key, [System.Data.OleDb.OleDbType]::Integer)
            $param.Value = $val
        }
        elseif ($val -is [double] -or $val -is [decimal]) {
            $param = $cmd.Parameters.Add($key, [System.Data.OleDb.OleDbType]::Double)
            $param.Value = [double]$val
        }
        else {
            $param = $cmd.Parameters.Add($key, [System.Data.OleDb.OleDbType]::VarWChar)
            $param.Value = [string]$val
        }
    }
    try {
        $cmd.ExecuteNonQuery() | Out-Null
    }
    finally {
        $cmd.Dispose()
    }
}

function Populate-RpaMainTable {
    param(
        [System.Data.OleDb.OleDbConnection]$Connection,
        [string]$TableName,
        [string]$IdPrefix,
        [string]$ExtraColName,
        [string]$ExtraColType,
        [string]$QueueName,
        [string[]]$Users,
        [string[]]$Machines,
        [string[]]$BusinessExceptions,
        [string[]]$SystemExceptions,
        [int]$RowCount,
        [scriptblock]$ExtraValueGenerator,
        [int]$Seed
    )

    $createSql = @"
CREATE TABLE [$TableName] (
    [RPA_ID] TEXT(40) PRIMARY KEY,
    [RPA_Received_Date] DATETIME NOT NULL,
    [RPA_Processed_Date] DATETIME,
    [RPA_Start_Time] DATETIME,
    [RPA_End_Time] DATETIME,
    [RPA_Processed_User] TEXT(80),
    [RPA_Processed_Machine] TEXT(60),
    [RPA_Status] TEXT(40) NOT NULL,
    [RPA_Exception_Reason] MEMO,
    [RPA_Queue_Name] TEXT(80),
    [RPA_Attempt_Count] INTEGER,
    [RPA_Duration_Sec] INTEGER,
    [RPA_Priority] TEXT(20),
    [$ExtraColName] $ExtraColType
)
"@
    Invoke-OleDbNonQuery -Connection $Connection -Sql $createSql

    $rand = New-Object System.Random($Seed)
    $priorities = @("High", "Normal", "Normal", "Low")
    $today = (Get-Date).Date

    for ($i = 1; $i -le $RowCount; $i++) {
        $rpaId = "{0}-{1:D4}" -f $IdPrefix, $i

        # Ensure rich data for Today (~50%), plus historical & backlog pending rows
        $isTodayRecord = ($i % 2 -eq 0)
        if ($isTodayRecord) {
            $receivedDate = $today.AddHours($rand.Next(6, 18)).AddMinutes($rand.Next(0, 60))
        }
        else {
            $receivedDate = $today.AddDays(-$rand.Next(1, 14)).AddHours($rand.Next(7, 19)).AddMinutes($rand.Next(0, 60))
        }

        $roll = $rand.Next(1, 101)
        if ($roll -le 52) {
            $status = "Completed"
        }
        elseif ($roll -le 70) {
            $status = "Business Exception"
        }
        elseif ($roll -le 84) {
            $status = "System Exception"
        }
        elseif ($roll -le 90) {
            $status = "Retried"
        }
        else {
            $status = "Pending"
        }

        $user = $Users[$rand.Next(0, $Users.Length)]
        $machine = $Machines[$rand.Next(0, $Machines.Length)]
        $priority = $priorities[$rand.Next(0, $priorities.Length)]
        $extraVal = & $ExtraValueGenerator $i $rand

        if ($status -eq "Pending") {
            $processedDate = $null
            $startTime = $null
            $endTime = $null
            $exceptionReason = $null
            $attempts = 0
            $duration = 0
            $user = $null
            $machine = $null
        }
        else {
            # Some older received items get processed today too
            $processedToday = $isTodayRecord -or ($rand.Next(1, 101) -le 35)
            if ($processedToday) {
                $startTime = $today.AddHours($rand.Next(7, 19)).AddMinutes($rand.Next(0, 55))
                if ($startTime -lt $receivedDate) {
                    $startTime = $receivedDate.AddMinutes($rand.Next(2, 30))
                }
            }
            else {
                $startTime = $receivedDate.AddMinutes($rand.Next(2, 95))
            }

            $duration = $rand.Next(8, 240)
            $endTime = $startTime.AddSeconds($duration)
            $processedDate = $endTime.Date

            if ($status -eq "Completed") {
                $exceptionReason = $null
                $attempts = 1
            }
            elseif ($status -eq "Retried") {
                $exceptionReason = $SystemExceptions[$rand.Next(0, $SystemExceptions.Length)]
                $attempts = $rand.Next(2, 4)
            }
            elseif ($status -eq "Business Exception") {
                $exceptionReason = $BusinessExceptions[$rand.Next(0, $BusinessExceptions.Length)]
                $attempts = 1
            }
            else {
                $exceptionReason = $SystemExceptions[$rand.Next(0, $SystemExceptions.Length)]
                $attempts = $rand.Next(2, 4)
            }
        }

        $insertSql = @"
INSERT INTO [$TableName] (
    [RPA_ID], [RPA_Received_Date], [RPA_Processed_Date], [RPA_Start_Time], [RPA_End_Time],
    [RPA_Processed_User], [RPA_Processed_Machine], [RPA_Status], [RPA_Exception_Reason],
    [RPA_Queue_Name], [RPA_Attempt_Count], [RPA_Duration_Sec], [RPA_Priority], [$ExtraColName]
) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
"@

        $cmd = $Connection.CreateCommand()
        $cmd.CommandText = $insertSql
        $vals = @(
            $rpaId, $receivedDate, $processedDate, $startTime, $endTime,
            $user, $machine, $status, $exceptionReason,
            $QueueName, $attempts, $duration, $priority, $extraVal
        )

        foreach ($v in $vals) {
            if ($null -eq $v) {
                $p = $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::VarWChar)
                $p.Value = [DBNull]::Value
            }
            elseif ($v -is [DateTime]) {
                $p = $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Date)
                $p.Value = $v
            }
            elseif ($v -is [int]) {
                $p = $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Integer)
                $p.Value = $v
            }
            elseif ($v -is [double]) {
                $p = $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::Double)
                $p.Value = $v
            }
            else {
                $p = $cmd.Parameters.Add("?", [System.Data.OleDb.OleDbType]::VarWChar)
                $p.Value = [string]$v
            }
        }
        $cmd.ExecuteNonQuery() | Out-Null
        $cmd.Dispose()
    }
}

# ==============================================================================
# 1. Finance\InvoiceProcessing_RPA.accdb
# ==============================================================================
$db1 = Join-Path $OutputRoot "Finance\InvoiceProcessing_RPA.accdb"
New-AccdbFile -FilePath $db1
$conn = New-Object System.Data.OleDb.OleDbConnection("Provider=Microsoft.ACE.OLEDB.16.0;Data Source=$db1;")
$conn.Open()
try {
    Populate-RpaMainTable `
        -Connection $conn `
        -TableName "RPA_Invoice_Queue" `
        -IdPrefix "RPA-INV" `
        -ExtraColName "Invoice_Amount" `
        -ExtraColType "DOUBLE" `
        -QueueName "AP_Invoice_Posting" `
        -Users @("bot_ap_01", "bot_ap_02", "svc_rpa_fin") `
        -Machines @("VDI-FIN-01", "VDI-FIN-02", "VDI-FIN-03") `
        -BusinessExceptions @("PO number mismatch against ERP", "Duplicate invoice detected", "Vendor tax ID missing", "Invoice total exceeds approval threshold") `
        -SystemExceptions @("SAP GUI session timeout", "OCR extraction service HTTP 503", "SharePoint attachment download failed") `
        -RowCount 35 `
        -ExtraValueGenerator { param($i, $r) [Math]::Round($r.Next(250, 25000) + $r.NextDouble(), 2) } `
        -Seed 101

    Invoke-OleDbNonQuery -Connection $conn -Sql @"
CREATE TABLE [Bot_Runners] (
    [Machine_Name] TEXT(50) PRIMARY KEY,
    [Environment] TEXT(30),
    [Bot_Version] TEXT(20),
    [Is_Active] TEXT(10)
)
"@
    foreach ($m in @(
        @("VDI-FIN-01", "Production", "2026.2.1", "Yes"),
        @("VDI-FIN-02", "Production", "2026.2.1", "Yes"),
        @("VDI-FIN-03", "Production", "2026.2.0", "Yes"),
        @("VDI-FIN-DR1", "DR", "2026.2.1", "Standby")
    )) {
        Invoke-OleDbNonQuery -Connection $conn -Sql "INSERT INTO [Bot_Runners] VALUES ('$($m[0])', '$($m[1])', '$($m[2])', '$($m[3])')"
    }

    Invoke-OleDbNonQuery -Connection $conn -Sql @"
CREATE TABLE [Vendor_Master] (
    [Vendor_Code] TEXT(20) PRIMARY KEY,
    [Vendor_Name] TEXT(100),
    [Payment_Terms] TEXT(30),
    [Region] TEXT(30)
)
"@
    foreach ($v in @(
        @("VND-1001", "Apex Industrial Supply", "Net 30", "North America"),
        @("VND-1002", "Meridian Cloud Services", "Net 45", "North America"),
        @("VND-1003", "EuroTech Logistics GmbH", "Net 30", "EMEA"),
        @("VND-1004", "Pacific Freight Systems", "Net 60", "APAC"),
        @("VND-1005", "Summit Office Solutions", "Net 15", "North America")
    )) {
        Invoke-OleDbNonQuery -Connection $conn -Sql "INSERT INTO [Vendor_Master] VALUES ('$($v[0])', '$($v[1])', '$($v[2])', '$($v[3])')"
    }
}
finally { $conn.Close(); $conn.Dispose() }

# ==============================================================================
# 2. Finance\PayrollReconciliation_RPA.accdb
# ==============================================================================
$db2 = Join-Path $OutputRoot "Finance\PayrollReconciliation_RPA.accdb"
New-AccdbFile -FilePath $db2
$conn = New-Object System.Data.OleDb.OleDbConnection("Provider=Microsoft.ACE.OLEDB.16.0;Data Source=$db2;")
$conn.Open()
try {
    Populate-RpaMainTable `
        -Connection $conn `
        -TableName "RPA_Payroll_Tasks" `
        -IdPrefix "RPA-PAY" `
        -ExtraColName "Department_Code" `
        -ExtraColType "TEXT(30)" `
        -QueueName "Payroll_GL_Reconciliation" `
        -Users @("bot_payroll_01", "bot_payroll_02") `
        -Machines @("VDI-PAY-01", "VDI-PAY-02") `
        -BusinessExceptions @("Employee cost center inactive", "Overtime hours exceed policy cap", "Bank routing code validation failed") `
        -SystemExceptions @("Workday API token expired", "Excel COM interop lock timeout", "SFTP server connection reset") `
        -RowCount 30 `
        -ExtraValueGenerator { param($i, $r) @("FIN-100", "ENG-200", "OPS-300", "HR-400", "SLS-500")[$r.Next(0, 5)] } `
        -Seed 202

    Invoke-OleDbNonQuery -Connection $conn -Sql @"
CREATE TABLE [Pay_Periods] (
    [Period_ID] TEXT(20) PRIMARY KEY,
    [Period_Name] TEXT(50),
    [Cycle_Type] TEXT(20),
    [Status] TEXT(20)
)
"@
    foreach ($p in @(
        @("PP-2026-22", "Nov 01 - Nov 15 2026", "Bi-Weekly", "Closed"),
        @("PP-2026-23", "Nov 16 - Nov 30 2026", "Bi-Weekly", "Closed"),
        @("PP-2026-24", "Dec 01 - Dec 15 2026", "Bi-Weekly", "Reconciling"),
        @("PP-2026-25", "Dec 16 - Dec 31 2026", "Bi-Weekly", "Open")
    )) {
        Invoke-OleDbNonQuery -Connection $conn -Sql "INSERT INTO [Pay_Periods] VALUES ('$($p[0])', '$($p[1])', '$($p[2])', '$($p[3])')"
    }
}
finally { $conn.Close(); $conn.Dispose() }

# ==============================================================================
# 3. Operations\OrderFulfillment_RPA.accdb
# ==============================================================================
$db3 = Join-Path $OutputRoot "Operations\OrderFulfillment_RPA.accdb"
New-AccdbFile -FilePath $db3
$conn = New-Object System.Data.OleDb.OleDbConnection("Provider=Microsoft.ACE.OLEDB.16.0;Data Source=$db3;")
$conn.Open()
try {
    Populate-RpaMainTable `
        -Connection $conn `
        -TableName "RPA_Order_Transactions" `
        -IdPrefix "RPA-ORD" `
        -ExtraColName "Warehouse_Code" `
        -ExtraColType "TEXT(25)" `
        -QueueName "Order_Dispatch_Sync" `
        -Users @("bot_ops_01", "bot_ops_02", "bot_ops_03") `
        -Machines @("VDI-OPS-01", "VDI-OPS-02", "VDI-OPS-03", "VDI-OPS-04") `
        -BusinessExceptions @("SKU out of stock at assigned warehouse", "Invalid shipping postal code", "Customer credit hold active") `
        -SystemExceptions @("Carrier label API returned 504 Gateway Timeout", "WMS UI element selector not found", "Database deadlock on inventory table") `
        -RowCount 40 `
        -ExtraValueGenerator { param($i, $r) @("WH-DAL", "WH-CHI", "WH-EWR", "WH-LAX")[$r.Next(0, 4)] } `
        -Seed 303

    Invoke-OleDbNonQuery -Connection $conn -Sql @"
CREATE TABLE [Warehouse_Nodes] (
    [Warehouse_Code] TEXT(20) PRIMARY KEY,
    [City] TEXT(50),
    [Carrier_Default] TEXT(30),
    [Daily_Capacity] INTEGER
)
"@
    foreach ($w in @(
        @("WH-DAL", "Dallas, TX", "FedEx", 4500),
        @("WH-CHI", "Chicago, IL", "UPS", 5200),
        @("WH-EWR", "Newark, NJ", "UPS", 4800),
        @("WH-LAX", "Los Angeles, CA", "FedEx", 6000)
    )) {
        Invoke-OleDbNonQuery -Connection $conn -Sql "INSERT INTO [Warehouse_Nodes] VALUES ('$($w[0])', '$($w[1])', '$($w[2])', $($w[3]))"
    }
}
finally { $conn.Close(); $conn.Dispose() }

# ==============================================================================
# 4. Healthcare\ClaimsAdjudication_RPA.accdb
# ==============================================================================
$db4 = Join-Path $OutputRoot "Healthcare\ClaimsAdjudication_RPA.accdb"
New-AccdbFile -FilePath $db4
$conn = New-Object System.Data.OleDb.OleDbConnection("Provider=Microsoft.ACE.OLEDB.16.0;Data Source=$db4;")
$conn.Open()
try {
    Populate-RpaMainTable `
        -Connection $conn `
        -TableName "RPA_Claims_Worklist" `
        -IdPrefix "RPA-CLM" `
        -ExtraColName "Payer_Name" `
        -ExtraColType "TEXT(50)" `
        -QueueName "Claims_Auto_Adjudication" `
        -Users @("bot_clm_01", "bot_clm_02", "svc_rpa_hc") `
        -Machines @("VDI-HC-01", "VDI-HC-02", "VDI-HC-03") `
        -BusinessExceptions @("CPT procedure code requires prior authorization", "Member policy terminated before service date", "Duplicate claim submission within 30 days") `
        -SystemExceptions @("EDI 837 parser failed on malformed segment", "Payer portal CAPTCHA/MFA challenge encountered", "Mainframe terminal emulator disconnected") `
        -RowCount 35 `
        -ExtraValueGenerator { param($i, $r) @("BlueCross", "Aetna", "UnitedHealth", "Cigna", "Medicare")[$r.Next(0, 5)] } `
        -Seed 404

    Invoke-OleDbNonQuery -Connection $conn -Sql @"
CREATE TABLE [Payer_Codes] (
    [Payer_ID] TEXT(20) PRIMARY KEY,
    [Payer_Name] TEXT(60),
    [SLA_Hours] INTEGER,
    [Portal_Type] TEXT(30)
)
"@
    foreach ($p in @(
        @("PYR-01", "BlueCross", 24, "EDI + Web"),
        @("PYR-02", "Aetna", 24, "API"),
        @("PYR-03", "UnitedHealth", 12, "API"),
        @("PYR-04", "Cigna", 48, "Web Portal"),
        @("PYR-05", "Medicare", 72, "EDI 837")
    )) {
        Invoke-OleDbNonQuery -Connection $conn -Sql "INSERT INTO [Payer_Codes] VALUES ('$($p[0])', '$($p[1])', $($p[2]), '$($p[3])')"
    }
}
finally { $conn.Close(); $conn.Dispose() }

# ==============================================================================
# 5. IT_Support\AccessProvisioning_RPA.accdb
# ==============================================================================
$db5 = Join-Path $OutputRoot "IT_Support\AccessProvisioning_RPA.accdb"
New-AccdbFile -FilePath $db5
$conn = New-Object System.Data.OleDb.OleDbConnection("Provider=Microsoft.ACE.OLEDB.16.0;Data Source=$db5;")
$conn.Open()
try {
    Populate-RpaMainTable `
        -Connection $conn `
        -TableName "RPA_Access_Requests" `
        -IdPrefix "RPA-IAM" `
        -ExtraColName "Target_System" `
        -ExtraColType "TEXT(50)" `
        -QueueName "IAM_Role_Provisioning" `
        -Users @("bot_iam_01", "bot_iam_02") `
        -Machines @("VDI-IAM-01", "VDI-IAM-02") `
        -BusinessExceptions @("Manager approval missing on ServiceNow ticket", "Requested AD group requires SOC2 justification", "Target user account is disabled in Entra ID") `
        -SystemExceptions @("Microsoft Graph API 429 Too Many Requests", "ServiceNow REST endpoint timeout", "LDAP bind failed on domain controller") `
        -RowCount 30 `
        -ExtraValueGenerator { param($i, $r) @("SAP S/4HANA", "Salesforce CRM", "Snowflake Analytics", "ServiceNow", "Azure DevOps")[$r.Next(0, 5)] } `
        -Seed 505

    Invoke-OleDbNonQuery -Connection $conn -Sql @"
CREATE TABLE [Application_Catalog] (
    [App_Code] TEXT(20) PRIMARY KEY,
    [Target_System] TEXT(60),
    [Owner_Team] TEXT(40),
    [Requires_Approval] TEXT(10)
)
"@
    foreach ($a in @(
        @("APP-01", "SAP S/4HANA", "ERP Platform", "Yes"),
        @("APP-02", "Salesforce CRM", "RevOps", "Yes"),
        @("APP-03", "Snowflake Analytics", "Data Engineering", "Yes"),
        @("APP-04", "ServiceNow", "ITSM", "No"),
        @("APP-05", "Azure DevOps", "Cloud Eng", "No")
    )) {
        Invoke-OleDbNonQuery -Connection $conn -Sql "INSERT INTO [Application_Catalog] VALUES ('$($a[0])', '$($a[1])', '$($a[2])', '$($a[3])')"
    }
}
finally { $conn.Close(); $conn.Dispose() }

Write-Host "Successfully created 5 sample Access (.accdb) databases in: $OutputRoot"
Get-ChildItem -Path $OutputRoot -Recurse -Filter *.accdb | Select-Object FullName, Length | Format-Table -AutoSize

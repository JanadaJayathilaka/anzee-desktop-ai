Add-Type -AssemblyName Microsoft.Data.Sqlite
$path = Join-Path $PWD.FullName 'Data\chat.db'
Write-Host "DBPath=$path"
if (-Not (Test-Path $path)) {
    Write-Host 'DB_MISSING'
    exit 0
}
$conn = [Microsoft.Data.Sqlite.SqliteConnection]::new("Data Source=$path")
$conn.Open()
$cmd = $conn.CreateCommand()
$cmd.CommandText = 'SELECT name, sql FROM sqlite_master WHERE type = ''table'' ORDER BY name;'
$reader = $cmd.ExecuteReader()
while ($reader.Read()) {
    Write-Host "TABLE:" + $reader.GetString(0)
    Write-Host $reader.GetString(1)
    Write-Host '---'
}
$reader.Close()
foreach ($table in @('Sessions','UserMessages','AiResponses','Models')) {
    $cmd2 = $conn.CreateCommand()
    $cmd2.CommandText = "SELECT count(*) FROM $table"
    try {
        $count = $cmd2.ExecuteScalar()
        Write-Host "$table count=$count"
    } catch {
        Write-Host "$table ERR: $_"
    }
}
$conn.Close()

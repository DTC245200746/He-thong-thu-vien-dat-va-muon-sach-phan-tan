$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = "library-check-" + [Guid]::NewGuid().ToString("N").Substring(0, 12)
$composeArgs = @("compose", "-p", $project, "-f", "$root/docker-compose.yml", "-f", "$PSScriptRoot/compose.integration.yml")

function Invoke-CheckedDocker {
    param([string[]]$Arguments)
    & docker @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Docker command failed ($LASTEXITCODE)." }
}

try {
    $upArgs = $composeArgs + @("up", "-d", "--build", "--wait", "--wait-timeout", "180")
    Invoke-CheckedDocker -Arguments $upArgs

    $port = & docker @composeArgs port api 8080
    if ($LASTEXITCODE -ne 0 -or $port -notmatch '127\.0\.0\.1:(\d+)') {
        throw "Cannot determine the API port."
    }
    $baseUrl = "http://127.0.0.1:$($Matches[1])"
    $ready = Invoke-RestMethod "$baseUrl/health/ready"
    if (-not $ready.database -or -not $ready.rabbitmq) { throw "API dependencies are not ready." }
    $books = Invoke-RestMethod "$baseUrl/books"
    if ($books.Count -lt 1) { throw "Seed books were not found." }
    Write-Host "Ready: PostgreSQL, RabbitMQ, API. Seed books: $($books.Count)."

    & "$PSScriptRoot/verify-reservation-queries.ps1" -BaseUrl $baseUrl

    # Domain-Driven Design has one copy in the fresh seed data.
    $userId = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1'
    $bookId = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa5'
    $body = @{ userId = $userId; bookId = $bookId } | ConvertTo-Json
    foreach ($expected in @('Reserved', 'Rejected')) {
        $created = Invoke-RestMethod -Method Post -Uri "$baseUrl/reservations" -ContentType 'application/json' -Body $body
        if ($created.status -ne 'Pending') { throw 'Expected Pending on creation.' }
        $result = $null
        for ($attempt = 0; $attempt -lt 30; $attempt++) {
            Start-Sleep -Seconds 1
            $result = Invoke-RestMethod "$baseUrl/reservations/$($created.reservationId)"
            if ($result.status -ne 'Pending') { break }
        }
        if ($result.status -ne $expected) { throw "Expected $expected, got $($result.status)." }
    }
    $book = Invoke-RestMethod "$baseUrl/books/$bookId"
    if ($book.availableCopies -ne 0) { throw 'Expected zero available copies.' }
    Write-Host 'Out-of-stock rejection verified.'
    Write-Host "Integration check passed on a fresh database."
}
catch {
    & docker @composeArgs logs --tail 60
    throw
}
finally {
    # The unique project owns these disposable volumes. The regular project is untouched.
    & docker @composeArgs down --volumes --remove-orphans --rmi local
    if ($LASTEXITCODE -ne 0) { Write-Warning "Could not remove test project $project." }
}

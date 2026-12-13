param(
    [string]$BaseUrl = "http://localhost:5156"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()

function Invoke-LibraryRequest {
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Method = "GET",
        [object]$Body
    )

    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::new($Method),
        "$BaseUrl$Path")

    if ($null -ne $Body) {
        $json = ConvertTo-Json -InputObject $Body -Compress
        $request.Content = [System.Net.Http.StringContent]::new(
            $json,
            [System.Text.Encoding]::UTF8,
            "application/json")
    }

    $response = $client.SendAsync($request).GetAwaiter().GetResult()
    $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $jsonBody = if ([string]::IsNullOrWhiteSpace($content)) { $null } else { ConvertFrom-Json -InputObject $content }

    [pscustomobject]@{
        StatusCode = [int]$response.StatusCode
        Json       = $jsonBody
    }
}

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw "Kiểm thử thất bại: $Message" }
}

$userId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"
$bookId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"
$missingId = "ffffffff-ffff-ffff-ffff-ffffffffffff"

# Tạo reservation để kiểm tra truy vấn và toàn bộ vòng đời mượn/trả.
$created = Invoke-LibraryRequest -Path "/reservations" -Method "POST" -Body @{
    userId = $userId
    bookId = $bookId
}
Assert-True ($created.StatusCode -eq 202) "POST /reservations phải trả 202."
$reservationId = [string]$created.Json.reservationId
Assert-True (-not [string]::IsNullOrWhiteSpace($reservationId)) "Phản hồi POST phải có reservationId."

 # Chờ Worker nhận message và giữ sách.
$reservation = $null
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    Start-Sleep -Seconds 1
    $reservation = Invoke-LibraryRequest -Path "/reservations/$reservationId"
    if ($reservation.StatusCode -ne 200) { throw "Không truy vấn được reservation vừa tạo." }
    if ($reservation.Json.status -ne "Pending") { break }
}
Assert-True ($reservation.Json.status -eq "Reserved") "Worker phải chuyển yêu cầu sang Reserved để tiếp tục kiểm tra mượn/trả."
Assert-True ($reservation.StatusCode -eq 200) "GET /reservations/{id} phải trả 200 cho ID tồn tại."
$returnedReservationId = [Guid]::Empty
$hasReturnedReservationId = [Guid]::TryParse([string]$reservation.Json.reservationId, [ref]$returnedReservationId)
Assert-True ($hasReturnedReservationId -and $returnedReservationId -eq [Guid]$reservationId) "Reservation ID trả về phải khớp. Giá trị tạo: '$reservationId'; giá trị truy vấn: '$($reservation.Json.reservationId)'."
Assert-True ($reservation.Json.status -in @("Pending", "Reserved", "Rejected", "Borrowed", "Returned")) "Status phải thuộc tập trạng thái hợp lệ."
Assert-True ($null -ne $reservation.Json.createdAtUtc) "Phản hồi reservation phải có createdAtUtc."
Assert-True ($null -ne $reservation.Json.updatedAtUtc) "Phản hồi reservation phải có updatedAtUtc."
Assert-True ($reservation.Json.PSObject.Properties.Name -contains "decisionReason") "Phản hồi reservation phải có decisionReason."

$bookBeforeReturn = Invoke-LibraryRequest -Path "/books/$bookId"
Assert-True ($bookBeforeReturn.StatusCode -eq 200) "Phải đọc được sách trước khi trả."
$copiesBeforeReturn = [int]$bookBeforeReturn.Json.availableCopies

$borrowed = Invoke-LibraryRequest -Path "/reservations/$reservationId/borrow" -Method "POST"
Assert-True ($borrowed.StatusCode -eq 200) "Chuyển Reserved sang Borrowed phải trả 200."
Assert-True ($borrowed.Json.status -eq "Borrowed") "Trạng thái sau khi mượn phải là Borrowed."

$returned = Invoke-LibraryRequest -Path "/reservations/$reservationId/return" -Method "POST"
Assert-True ($returned.StatusCode -eq 200) "Chuyển Borrowed sang Returned phải trả 200."
Assert-True ($returned.Json.status -eq "Returned") "Trạng thái sau khi trả phải là Returned."

$bookAfterReturn = Invoke-LibraryRequest -Path "/books/$bookId"
Assert-True ([int]$bookAfterReturn.Json.availableCopies -eq ($copiesBeforeReturn + 1)) "Trả sách phải tăng AvailableCopies đúng một."

$duplicateReturn = Invoke-LibraryRequest -Path "/reservations/$reservationId/return" -Method "POST"
Assert-True ($duplicateReturn.StatusCode -eq 409) "Trả lặp phải bị từ chối với 409."
$bookAfterDuplicate = Invoke-LibraryRequest -Path "/books/$bookId"
Assert-True ([int]$bookAfterDuplicate.Json.availableCopies -eq [int]$bookAfterReturn.Json.availableCopies) "Trả lặp không được tăng tồn kho thêm lần nữa."

$invalidBorrow = Invoke-LibraryRequest -Path "/reservations/$reservationId/borrow" -Method "POST"
Assert-True ($invalidBorrow.StatusCode -eq 409) "Mượn lại sau khi đã trả phải bị từ chối với 409."

$finalReservation = Invoke-LibraryRequest -Path "/reservations/$reservationId"
Assert-True ($finalReservation.Json.status -eq "Returned") "GET /reservations/{id} phải phản ánh trạng thái cuối."
$history = Invoke-LibraryRequest -Path "/users/$userId/reservations"
Assert-True ($history.StatusCode -eq 200) "GET /users/{userId}/reservations phải trả 200 cho user tồn tại."
$matchingReservation = @($history.Json | Where-Object { $_.reservationId -eq $reservationId })
Assert-True ($matchingReservation.Count -eq 1) "Lịch sử người dùng phải chứa reservation vừa tạo đúng một lần."
$summary = $matchingReservation[0]
foreach ($field in @("reservationId", "bookId", "bookTitle", "status", "createdAtUtc", "updatedAtUtc", "decisionReason")) {
    Assert-True ($summary.PSObject.Properties.Name -contains $field) "Summary phải có trường $field."
}
Assert-True ($summary.bookId -eq $bookId) "Book ID trong lịch sử phải khớp."
Assert-True ($summary.status -eq "Returned") "Lịch sử người dùng phải phản ánh trạng thái Returned."
Assert-True (-not [string]::IsNullOrWhiteSpace($summary.bookTitle)) "Lịch sử phải có tên sách."

$missingReservation = Invoke-LibraryRequest -Path "/reservations/$missingId"
Assert-True ($missingReservation.StatusCode -eq 404) "GET /reservations/{id} phải trả 404 khi không tìm thấy."
Assert-True ($missingReservation.Json.title -eq "Không tìm thấy yêu cầu đặt mượn.") "404 reservation phải có ProblemDetails rõ ràng."

$missingUser = Invoke-LibraryRequest -Path "/users/$missingId/reservations"
Assert-True ($missingUser.StatusCode -eq 404) "GET /users/{userId}/reservations phải trả 404 khi user không tồn tại."
Assert-True ($missingUser.Json.title -eq "Không tìm thấy người dùng.") "404 user phải có ProblemDetails rõ ràng."

$client.Dispose()
Write-Host "Đạt: tra cứu, trạng thái mượn/trả, tồn kho không cộng lặp, trạng thái sai và hai trường hợp 404."

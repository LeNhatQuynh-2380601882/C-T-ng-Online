$base = "http://localhost:5227/api"
$u = "qa_" + (Get-Random -Maximum 99999)
$pw = "Abc@1234"

function Check($name, $ok) { Write-Host ("[{0}] {1}" -f ($(if($ok){"PASS"}else{"FAIL"})), $name) -ForegroundColor ($(if($ok){"Green"}else{"Red"})) }

# TC01
try { Invoke-RestMethod "$base/auth/register" -Method Post -ContentType "application/json" -Body "{`"username`":`"ab`",`"password`":`"$pw`",`"confirmPassword`":`"$pw`",`"acceptTerms`":true}" | Out-Null; Check "TC01 ten ngan -> 400" $false } catch { Check "TC01 ten ngan -> 400" ($_.Exception.Message -match "400") }
# TC02
try { Invoke-RestMethod "$base/auth/register" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`",`"password`":`"weak`",`"confirmPassword`":`"weak`",`"acceptTerms`":true}" | Out-Null; Check "TC02 pass yeu -> 400" $false } catch { Check "TC02 pass yeu -> 400" ($_.Exception.Message -match "400") }
# TC06
$r = Invoke-RestMethod "$base/auth/register" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`",`"password`":`"$pw`",`"confirmPassword`":`"$pw`",`"acceptTerms`":true}"
Check "TC06 register OK" ($r.otpPreview.Length -eq 6)
# TC08
$v = Invoke-RestMethod "$base/auth/verify-otp" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`",`"otp`":`"$($r.otpPreview)`"}"
Check "TC08 verify OTP" ($v.message -match "thanh cong")
# TC09 login user chưa verify
try { Invoke-RestMethod "$base/auth/login" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`",`"password`":`"$pw`"}" | Out-Null; Check "TC09 login OK sau verify" $true } catch { Check "TC09" $false }
# TC10 sai pass
try { Invoke-RestMethod "$base/auth/login" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`",`"password`":`"Wrong@1`"}" | Out-Null; Check "TC10 sai pass -> 401" $false } catch { Check "TC10 sai pass -> 401" ($_.Exception.Message -match "401") }
# TC12 quên mk
$f = Invoke-RestMethod "$base/auth/forgot-password" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`"}"
Check "TC12 forgot OTP" ($f.otpPreview.Length -eq 6)
# TC13 reset
$rp = Invoke-RestMethod "$base/auth/reset-password" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u`",`"otp`":`"$($f.otpPreview)`",`"newPassword`":`"$pw`",`"confirmPassword`":`"$pw`"}"
Check "TC13 reset OK" ($rp.message -match "thanh cong")
# TC14 đổi mk old sai
try { Invoke-RestMethod "$base/auth/change-password" -Method Post -ContentType "application/json" -Body "{`"userId`":$($r.userId),`"oldPassword`":`"Wrong@1`",`"newPassword`":`"$pw`",`"confirmPassword`":`"$pw`"}" | Out-Null; Check "TC14 old sai -> 401" $false } catch { Check "TC14 old sai -> 401" ($_.Exception.Message -match "401") }
# TC18 update profile
$pr = Invoke-RestMethod "$base/auth/profile" -Method Put -ContentType "application/json" -Body "{`"userId`":$($r.userId),`"fullName`":`"QA Updated`",`"email`":`"$u@mail.com`"}"
Check "TC18 update profile" ($pr.fullName -eq "QA Updated")
# TC19 logout
Check "TC19 logout" ((Invoke-RestMethod "$base/auth/logout" -Method Post).message -match "dang xuat")
# TC22 tạo phòng
$room = Invoke-RestMethod "$base/rooms" -Method Post -ContentType "application/json" -Body "{`"hostUserId`":$($r.userId),`"name`":`"QA Phong`",`"isPrivate`":false,`"colorMode`":`"RED`"}"
Check "TC22 create room" ($room.code.Length -eq 6)
# TC23 danh sách
$list = Invoke-RestMethod "$base/rooms"
Check "TC23 list rooms" ($list.Count -ge 1)
# TC26 ready+start (user2 join)
$u2 = "qa2_" + (Get-Random -Maximum 99999)
$r2 = Invoke-RestMethod "$base/auth/register" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u2`",`"password`":`"$pw`",`"confirmPassword`":`"$pw`",`"acceptTerms`":true}"
Invoke-RestMethod "$base/auth/verify-otp" -Method Post -ContentType "application/json" -Body "{`"username`":`"$u2`",`"otp`":`"$($r2.otpPreview)`"}" | Out-Null
Invoke-RestMethod "$base/rooms/$($room.code)/join" -Method Post -ContentType "application/json" -Body "{`"guestUserId`":$($r2.userId)}" | Out-Null
Invoke-RestMethod "$base/rooms/$($room.code)/ready" -Method Post -ContentType "application/json" -Body "{`"userId`":$($r.userId),`"ready`":true}" | Out-Null
Invoke-RestMethod "$base/rooms/$($room.code)/ready" -Method Post -ContentType "application/json" -Body "{`"userId`":$($r2.userId),`"ready`":true}" | Out-Null
$st = Invoke-RestMethod "$base/rooms/$($room.code)/start" -Method Post -ContentType "application/json" -Body "{`"hostUserId`":$($r.userId)}"
Check "TC26 start PLAYING" ($st.status -eq "PLAYING")
# ===== Helpers cho TC27-TC29 =====
function PostJson($path, $body) {
    Invoke-RestMethod "$base$path" -Method Post -ContentType "application/json" -Body ($body | ConvertTo-Json -Compress) -ErrorAction Stop
}

function New-QaUser($prefix) {
    $name = $prefix + "_" + [guid]::NewGuid().ToString("N").Substring(0, 10)
    $r = PostJson "/auth/register" @{ username = $name; password = $pw; confirmPassword = $pw; acceptTerms = $true }
    PostJson "/auth/verify-otp" @{ username = $name; otp = "$($r.otpPreview)" } | Out-Null
    return @{ id = $r.userId; name = $name }
}

function New-QaRoom($hostId, $roomName, $color) {
    PostJson "/rooms" @{ hostUserId = $hostId; name = $roomName; isPrivate = $false; colorMode = $color }
}

function Fail-Case($tc, $err) {
    $detail = if ($err.ErrorDetails.Message) { $err.ErrorDetails.Message } else { $err.Exception.Message }
    Write-Host "  -> $detail (dong $($err.InvocationInfo.ScriptLineNumber))" -ForegroundColor Yellow
    Check $tc $false
}

# TC27: host roi phong, guest len lam host
try {
    $h = New-QaUser "h27"
    $g = New-QaUser "g27"
    $room = New-QaRoom $h.id "QA Leave" "BLACK"
    PostJson "/rooms/$($room.code)/join" @{ guestUserId = $g.id } | Out-Null
    $lv = PostJson "/rooms/$($room.code)/leave" @{ userId = $h.id }
    Check "TC27 transfer host" ($lv.hostUsername -eq $g.name -and $lv.hostId -eq $g.id -and $null -eq $lv.guestId)
} catch { Fail-Case "TC27 transfer host" $_ }

# TC28: moi nguoi dang o phong khac -> 400
try {
    $a = New-QaUser "a28"
    $b = New-QaUser "b28"
    $roomA = New-QaRoom $a.id "QA Room A" "RED"
    $roomB = New-QaRoom $b.id "QA Room B" "RANDOM"

    $status = 200
    try {
        PostJson "/rooms/$($roomB.code)/invite" @{ hostUserId = $b.id; inviteeUserId = $a.id } | Out-Null
    } catch {
        if (-not $_.Exception.Response) { throw }
        $status = [int]$_.Exception.Response.StatusCode
    }
    Check "TC28 invite o phong khac -> 400" ($status -eq 400)
} catch { Fail-Case "TC28 invite o phong khac -> 400" $_ }

# TC29: moi nguoi dang ranh, nguoi do accept
try {
    $b = New-QaUser "b29"
    $c = New-QaUser "c29"
    $room = New-QaRoom $b.id "QA Invite" "RANDOM"
    $inv = PostJson "/rooms/$($room.code)/invite" @{ hostUserId = $b.id; inviteeUserId = $c.id }
    $acc = PostJson "/invites/$($inv.id)/accept" @{ userId = $c.id }
    Check "TC29 accept invite" ($acc.guestUsername -eq $c.name)
} catch { Fail-Case "TC29 accept invite" $_ }
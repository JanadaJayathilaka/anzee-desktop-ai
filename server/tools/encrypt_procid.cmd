@echo off
title Anzee Processor ID Encrypter
cls
echo ====================================================
echo           Anzee Processor ID Encrypter
echo ====================================================
echo.

powershell -NoProfile -Command ^
    "$plain = Read-Host 'Enter the plain Processor ID';" ^
    "if ([string]::IsNullOrWhiteSpace($plain)) { Write-Host 'No input provided.' -ForegroundColor Yellow; exit };" ^
    "try {" ^
    "    $keyHex = '0762b27e002835ab1412cd4e27fe29526f80ca948df80aec44c61ee98a2c3cb8';" ^
    "    $key = New-Object Byte[] ($keyHex.Length / 2);" ^
    "    for ($i = 0; $i -lt $keyHex.Length; $i += 2) {" ^
    "        $key[$i/2] = [System.Convert]::ToByte($keyHex.Substring($i, 2), 16);" ^
    "    }" ^
    "    $aes = [System.Security.Cryptography.Aes]::Create();" ^
    "    $aes.Key = $key;" ^
    "    $aes.GenerateIV();" ^
    "    $enc = $aes.CreateEncryptor();" ^
    "    $plainBytes = [System.Text.Encoding]::UTF8.GetBytes($plain.Trim());" ^
    "    $cipherBytes = $enc.TransformFinalBlock($plainBytes, 0, $plainBytes.Length);" ^
    "    $result = New-Object Byte[] ($aes.IV.Length + $cipherBytes.Length);" ^
    "    [System.Buffer]::BlockCopy($aes.IV, 0, $result, 0, $aes.IV.Length);" ^
    "    [System.Buffer]::BlockCopy($cipherBytes, 0, $result, $aes.IV.Length, $cipherBytes.Length);" ^
    "    $base64 = [System.Convert]::ToBase64String($result);" ^
    "    Write-Host '----------------------------------------' -ForegroundColor Gray;" ^
    "    Write-Host 'Encrypted Processor ID (Base64): ' -NoNewline -ForegroundColor Gray;" ^
    "    Write-Host $base64 -ForegroundColor Green;" ^
    "    Write-Host '----------------------------------------' -ForegroundColor Gray;" ^
    "} catch {" ^
    "    Write-Host 'Encryption failed.' -ForegroundColor Red;" ^
    "    Write-Host $_.Exception.Message -ForegroundColor Red;" ^
    "}"
echo.
pause

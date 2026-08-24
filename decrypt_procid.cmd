@echo off
title Anzee Processor ID Decrypter
cls
echo ====================================================
echo           Anzee Processor ID Decrypter
echo ====================================================
echo.

powershell -NoProfile -Command ^
    "$base64 = Read-Host 'Enter the encrypted Processor ID (Base64)';" ^
    "if ([string]::IsNullOrWhiteSpace($base64)) { Write-Host 'No input provided.' -ForegroundColor Yellow; exit };" ^
    "try {" ^
    "    $data = [System.Convert]::FromBase64String($base64.Trim());" ^
    "    $keyHex = '0762b27e002835ab1412cd4e27fe29526f80ca948df80aec44c61ee98a2c3cb8';" ^
    "    $key = New-Object Byte[] ($keyHex.Length / 2);" ^
    "    for ($i = 0; $i -lt $keyHex.Length; $i += 2) {" ^
    "        $key[$i/2] = [System.Convert]::ToByte($keyHex.Substring($i, 2), 16);" ^
    "    }" ^
    "    if ($data.Length -le 16) { throw 'Input is too short to contain a valid IV and Ciphertext.' };" ^
    "    $iv = New-Object Byte[] 16;" ^
    "    [System.Buffer]::BlockCopy($data, 0, $iv, 0, 16);" ^
    "    $cipher = New-Object Byte[] ($data.Length - 16);" ^
    "    [System.Buffer]::BlockCopy($data, 16, $cipher, 0, $cipher.Length);" ^
    "    $aes = [System.Security.Cryptography.Aes]::Create();" ^
    "    $aes.Key = $key;" ^
    "    $aes.IV = $iv;" ^
    "    $aes.Mode = [System.Security.Cryptography.CipherMode]::CBC;" ^
    "    $dec = $aes.CreateDecryptor();" ^
    "    $plainBytes = $dec.TransformFinalBlock($cipher, 0, $cipher.Length);" ^
    "    $plainText = [System.Text.Encoding]::UTF8.GetString($plainBytes);" ^
    "    Write-Host '----------------------------------------' -ForegroundColor Gray;" ^
    "    Write-Host 'Decrypted Processor ID: ' -NoNewline -ForegroundColor Gray;" ^
    "    Write-Host $plainText -ForegroundColor Green;" ^
    "    Write-Host '----------------------------------------' -ForegroundColor Gray;" ^
    "} catch {" ^
    "    Write-Host 'Decryption failed: Please check if the Base64 input is valid.' -ForegroundColor Red;" ^
    "    Write-Host $_.Exception.Message -ForegroundColor Red;" ^
    "}"
echo.
pause

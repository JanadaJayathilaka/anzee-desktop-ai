# Anzee Backend API — PM2 Deployment Guide

This folder contains the complete, standalone ASP.NET Core 8 Web API backend (`AnzeeBackendAPI`) ready to run on your AWS Ubuntu server (`18.219.69.91` / `~/aihub`) using **PM2**.

---

## Why `Could not load file or assembly 'Microsoft.AspNetCore.Routing'` Happened

1. Stale publish files were present in `./publish` from a previous build.
2. The server's shared .NET framework was missing ASP.NET Core web assemblies.
3. Adding `<CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>` to `AnzeeBackendAPI.csproj` and running `rm -rf ./publish` before building forces MSBuild to copy **all ASP.NET Core assemblies (including `Microsoft.AspNetCore.Routing.dll`) directly into `./publish/`**.

---

## 4-Step Fix & Deployment Commands (Run on Server `~/aihub`)

SSH into your server and run these commands in `~/aihub`:

```bash
cd ~/aihub

# 1. Delete old stale publish directory completely
rm -rf ./publish

# 2. Build self-contained Linux executable (includes Microsoft.AspNetCore.Routing.dll & all dependencies)
dotnet publish AnzeeBackendAPI.csproj -c Release -r linux-x64 --self-contained true -o ./publish

# 3. Grant executable permission to binary
chmod +x ./publish/AnzeeBackendAPI

# 4. Restart process in PM2
pm2 delete anzee-backend
pm2 start ecosystem.config.js
pm2 save

# 5. Verify status & logs (should show online with 0 errors)
pm2 status
pm2 logs anzee-backend --lines 20
sudo ss -tulpn | grep 5005
```

Your API is live at: `http://18.219.69.91:5005/`

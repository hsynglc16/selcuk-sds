Write-Host "==========================================================" -ForegroundColor Yellow
Write-Host "  Selçuk Üniversitesi Sınav Değerlendirme Sistemi (SDS)" -ForegroundColor Yellow
Write-Host "==========================================================" -ForegroundColor Yellow
Write-Host ""
Write-Host "1) Backend API (http://localhost:5000) yeni pencerede başlatılıyor..." -ForegroundColor Cyan
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$PSScriptRoot'; dotnet run --project backend/SelcukSDS.Api.csproj"

Write-Host "2) Frontend Web Arayüzü (http://localhost:5173) başlatılıyor..." -ForegroundColor Green
npm run dev --prefix frontend

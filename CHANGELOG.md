# Changelog

All notable changes to **Netak (نتك)** will be documented in this file.

## [1.0.0] - 2026-12-02
### Added
- **Multi-Network Isolation Engine (`Netak.Core`)**: Automatic Wi-Fi SSID detection and strict traffic isolation between networks (e.g., `Jub` Yemen 4G modem and `الاسطوره` local hotspot).
- **Persistent SQLite Storage (WAL Mode)**: Crash-safe local database storing hourly/daily/weekly/monthly consumption and full package history.
- **Smart Package Manager & Forecasting**: Track 15 GB / 25 GB / 60 GB / 130 GB data bundles with automatic archiving and remaining-days prediction.
- **Embedded Yemen 4G Portal (`ptc.gov.ye/4g`)**: Built-in WebView2 portal with subscriber number persistence, Arabic-to-English digit normalization, and one-click balance sync.
- **Windows Protection & Firewall Controller**: One-click Windows Update & Delivery Optimization blocker, Metered Connection toggle, and per-app Windows Firewall blocking.
- **Automated Test Suite (`Netak.Tests`)**: xUnit tests covering network switching isolation, counter reset safety, package archiving, and digit normalization.
- **CI/CD Pipeline**: GitHub Actions workflow for automated testing and self-contained `Netak.exe` release builds.

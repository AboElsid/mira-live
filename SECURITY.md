# Security Policy · Mira Live

## Verifying Official Releases

Every official release of **Mira Live** by **Dr.AD - AD STUDIO** includes a `SHA256SUMS.txt` file attached to the GitHub Release and mirrored in the repository root.

Verify downloads on Windows PowerShell:

```powershell
Get-FileHash .\Mira-2.1.0-Windows-x64.zip -Algorithm SHA256
Get-FileHash .\Mira.exe -Algorithm SHA256
```

## Privacy Guarantees

- **Zero Telemetry:** Mira does not collect analytics, usage metrics, or crash reports.
- **Local-First:** The on-device Moonshine engine processes all audio locally with no network access.
- **Isolated Bridge:** When using Google via Chrome/Edge, audio is streamed only over a private `127.0.0.1` loopback WebSocket authenticated with a random per-session token.
- **Credentials:** Optional Azure Speech keys remain in memory for the active session and are never written to disk.

## Reporting a Vulnerability

If you discover a security issue, please email **aboelsid00@gmail.com** or open a private security advisory on GitHub.

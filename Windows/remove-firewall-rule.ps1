# Run PowerShell as Administrator.
Get-NetFirewallRule -DisplayName 'Kir Desktop Screen Receiver' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Write-Host 'Kir Desktop firewall rule removed.' -ForegroundColor Green

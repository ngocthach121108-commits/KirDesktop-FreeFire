# Run PowerShell as Administrator. Restricts the receiver rule to Private networks.
param([ValidateRange(1024,65535)][int]$Port = 47821)
$ruleName = 'Kir Desktop Screen Receiver'
Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port -Profile Private | Out-Null
Write-Host "Allowed inbound TCP $Port on Private networks only." -ForegroundColor Green

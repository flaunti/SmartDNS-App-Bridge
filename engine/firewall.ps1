param(
    [Parameter(Mandatory=$true)][ValidateSet('Add','Remove')][string]$Action,
    [Parameter(Mandatory=$true)][string]$Program,
    [Parameter(Mandatory=$true)][int]$Port
)
$ErrorActionPreference = 'Stop'
$name = 'SmartDNS-AppBridge-v01-LocalRelay'
$group = 'SmartDNS App Bridge v0.1'
if ($Action -eq 'Remove') {
    Get-NetFirewallRule -Name $name -ErrorAction SilentlyContinue |
        Where-Object { $_.Group -eq $group } | Remove-NetFirewallRule
    exit 0
}
$existing = Get-NetFirewallRule -Name $name -ErrorAction SilentlyContinue
if ($existing -and $existing.Group -ne $group) {
    throw 'A firewall rule with this name already belongs to another application.'
}
if ($existing) { $existing | Remove-NetFirewallRule }
New-NetFirewallRule -Name $name -DisplayName 'SmartDNS App Bridge local relay' -Group $group `
    -Direction Inbound -Action Allow -Program $Program -Protocol TCP -LocalPort $Port `
    -Profile Any -EdgeTraversalPolicy Block | Out-Null

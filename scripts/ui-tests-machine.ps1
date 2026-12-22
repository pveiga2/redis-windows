<#
.SYNOPSIS
  Lets a TEST MACHINE sign in by itself, so scripts\ui-tests.ps1 has a desktop
  to click on, and takes that back again.

.DESCRIPTION
  -Prepare  adds the local administrator "RedisUiTest" with a random password
            that nobody sees, and lets Windows sign it in at every start. The
            password is kept where Windows itself looks for it (an LSA secret,
            as Sysinternals Autologon does), not readable in the registry.
            Existing accounts and their passwords are not touched.
  -Scaling  sets the display scaling of that user (100, 125, 150 ...).
  -Undo     removes the automatic sign-in, the user and its files again.

  Restart Windows after -Prepare and after -Scaling. Never use this on a machine
  that matters: whoever can reach its screen is signed in as administrator.
#>
[CmdletBinding(DefaultParameterSetName = 'Prepare')]
param(
    [Parameter(ParameterSetName = 'Prepare', Mandatory)][switch]$Prepare,
    [Parameter(ParameterSetName = 'Scaling', Mandatory)][ValidateRange(100, 300)][int]$Scaling,
    [Parameter(ParameterSetName = 'Undo', Mandatory)][switch]$Undo,
    [switch]$TestMachine
)
$ErrorActionPreference = 'Stop'
if (-not $TestMachine) { throw 'This lets the machine sign in by itself as administrator. Only for a test machine, with -TestMachine.' }
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this from an elevated PowerShell.' }

$user = 'RedisUiTest'
$winlogon = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
$logonScreen = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI'
$serverManager = 'HKLM:\SOFTWARE\Microsoft\ServerManager'
$networkPrompt = 'HKLM:\SYSTEM\CurrentControlSet\Control\Network\NewNetworkWindowOff'

Add-Type -Namespace RedisUiTests -Name Lsa -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] struct LSA_STRING { public ushort Length, MaximumLength; public IntPtr Buffer; }
[StructLayout(LayoutKind.Sequential)] struct ATTRIBUTES { public int Length; public IntPtr Root, Name; public int Flags; public IntPtr Descriptor, Quality; }
[DllImport("advapi32.dll")] static extern int LsaOpenPolicy(IntPtr system, ref ATTRIBUTES attributes, int access, out IntPtr policy);
[DllImport("advapi32.dll")] static extern int LsaStorePrivateData(IntPtr policy, ref LSA_STRING key, IntPtr data);
[DllImport("advapi32.dll")] static extern int LsaNtStatusToWinError(int status);
[DllImport("advapi32.dll")] static extern int LsaClose(IntPtr policy);
static LSA_STRING Make(string text) {
    return new LSA_STRING { Buffer = Marshal.StringToHGlobalUni(text), Length = (ushort)(text.Length * 2), MaximumLength = (ushort)(text.Length * 2 + 2) };
}
// Stores a secret, or deletes it when value is null.
public static void Store(string name, string value) {
    var attributes = new ATTRIBUTES(); IntPtr policy;
    int error = LsaNtStatusToWinError(LsaOpenPolicy(IntPtr.Zero, ref attributes, 0x20, out policy));
    if (error != 0) throw new System.ComponentModel.Win32Exception(error);
    try {
        var key = Make(name); IntPtr data = IntPtr.Zero;
        if (value != null) { data = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(LSA_STRING))); Marshal.StructureToPtr(Make(value), data, false); }
        error = LsaNtStatusToWinError(LsaStorePrivateData(policy, ref key, data));
        if (error != 0 && !(value == null && error == 2)) throw new System.ComponentModel.Win32Exception(error);
    } finally { LsaClose(policy); }
}
'@

if ($Prepare) {
    if ((Get-ItemProperty $winlogon).AutoAdminLogon -eq '1' -and (Get-ItemProperty $winlogon).DefaultUserName -ne $user) {
        throw "This machine already signs in $((Get-ItemProperty $winlogon).DefaultUserName) by itself. Nothing was changed."
    }
    $bytes = New-Object byte[] 24
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    $password = [Convert]::ToBase64String($bytes) + 'aA1!'
    $secure = ConvertTo-SecureString $password -AsPlainText -Force
    if (Get-LocalUser -Name $user -ErrorAction SilentlyContinue) { Set-LocalUser -Name $user -Password $secure }
    else {
        New-LocalUser -Name $user -Password $secure -PasswordNeverExpires -AccountNeverExpires -Description 'Clicks through RedisManager.exe in its tests' | Out-Null
        Add-LocalGroupMember -SID 'S-1-5-32-544' -Member $user
    }
    [RedisUiTests.Lsa]::Store('DefaultPassword', $password)
    Remove-ItemProperty $winlogon -Name DefaultPassword -ErrorAction SilentlyContinue
    Set-ItemProperty $winlogon -Name DefaultUserName -Value $user
    Set-ItemProperty $winlogon -Name DefaultDomainName -Value $env:COMPUTERNAME
    Set-ItemProperty $winlogon -Name AutoAdminLogon -Value '1'
    # Nothing else should open on that desktop: no Server Manager, no "make this PC discoverable?".
    if (Test-Path $serverManager) { Set-ItemProperty $serverManager -Name DoNotOpenServerManagerAtLogon -Value 1 -Type DWord }
    if (-not (Test-Path $networkPrompt)) { New-Item $networkPrompt | Out-Null }
    Write-Host "Done. After a restart, $user signs in by itself."
}

if ($Scaling) {
    $sid = (Get-LocalUser -Name $user).SID.Value
    $desktop = "Registry::HKEY_USERS\$sid\Control Panel\Desktop"
    if (-not (Test-Path $desktop)) { throw "$user is not signed in, so its settings can't be changed now. Restart after -Prepare first." }
    Set-ItemProperty $desktop -Name LogPixels -Value ([int](96 * $Scaling / 100)) -Type DWord
    Set-ItemProperty $desktop -Name Win8DpiScaling -Value 1 -Type DWord
    Write-Host "Done. After a restart, the desktop of $user is shown at $Scaling%."
}

if ($Undo) {
    if ((Get-ItemProperty $winlogon).DefaultUserName -eq $user) {
        Set-ItemProperty $winlogon -Name AutoAdminLogon -Value '0'
        Set-ItemProperty $winlogon -Name DefaultUserName -Value ''
        [RedisUiTests.Lsa]::Store('DefaultPassword', [NullString]::Value) # deletes it; a plain $null would arrive as ""
    }
    if (Test-Path $serverManager) { Remove-ItemProperty $serverManager -Name DoNotOpenServerManagerAtLogon -ErrorAction SilentlyContinue }
    Remove-Item $networkPrompt -ErrorAction SilentlyContinue
    $account = Get-LocalUser -Name $user -ErrorAction SilentlyContinue
    if ($account) {
        # Sign it out first, or its files can't be deleted.
        $savedPreference = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        foreach ($line in (quser 2>$null)) { if ($line -match "^[ >]$user\s+(?:\S+\s+)?(\d+)\s") { logoff $Matches[1] } }
        $ErrorActionPreference = $savedPreference
        for ($i = 0; $i -lt 30 -and (Test-Path "Registry::HKEY_USERS\$($account.SID.Value)"); $i++) { Start-Sleep -Seconds 1 }
        Get-CimInstance Win32_UserProfile -Filter "SID='$($account.SID.Value)'" | Remove-CimInstance
        Remove-LocalUser -Name $user
        # The sign-in screen offers the last user: not one that is gone.
        if ((Get-ItemProperty $winlogon).LastUsedUsername -like "*$user") { Remove-ItemProperty $winlogon -Name LastUsedUsername }
        if ((Get-ItemProperty $logonScreen).LastLoggedOnUserSID -eq $account.SID.Value) {
            Remove-ItemProperty $logonScreen -Name LastLoggedOnUser, LastLoggedOnSAMUser, LastLoggedOnDisplayName, LastLoggedOnUserSID, SelectedUserSID -ErrorAction SilentlyContinue
        }
    }
    Write-Host "Done. Nobody is signed in by itself any more, and $user is gone."
}

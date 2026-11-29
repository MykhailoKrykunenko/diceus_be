<#
.SYNOPSIS
    One-time setup: creates the Azure resources for the Claims Module and wires GitHub Actions to them.

.DESCRIPTION
    1. Creates the resource group and deploys infra/main.bicep (App Service B1, Azure SQL Basic, Storage,
       Key Vault, Static Web App Free). Generates the SQL and JWT secrets; they go to Key Vault and GitHub,
       never to the repository.
    2. Creates an Entra ID app registration for GitHub Actions with OpenID Connect federated credentials
       (branch main and environment production) and gives it Contributor on the resource group only.
    3. Sets the GitHub repository variables and secrets with the GitHub CLI if it is installed and signed in;
       otherwise prints them so they can be added by hand.

    Re-running is safe: the deployment is incremental. Secrets are regenerated on every run unless passed in,
    so pass -SqlAdminPassword / -SqlAppPassword / -JwtSigningKey to keep existing ones.

    Requires: Azure CLI (az login done), Owner or User Access Administrator on the subscription (for the role
    assignments), optionally GitHub CLI (gh auth login done). Costs: App Service B1 and Azure SQL Basic are paid
    (roughly 13 + 5 USD per month); everything else is free tier or pennies.

.EXAMPLE
    ./infra/setup-azure.ps1 -SubscriptionId <guid> -ResourceGroup rg-diceus-claims -NamePrefix diceus-claims -GitHubRepo <owner>/<repo>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $SubscriptionId,
    [Parameter(Mandatory)] [string] $ResourceGroup,
    [Parameter(Mandatory)] [ValidatePattern('^[a-z][a-z0-9-]{2,15}$')] [string] $NamePrefix,
    [Parameter(Mandatory)] [ValidatePattern('^[^/]+/[^/]+$')] [string] $GitHubRepo,
    # West Europe often refuses new subscriptions; Sweden Central, North Europe and Poland Central usually accept them.
    [string] $Location = 'swedencentral',
    # Region for App Service only; defaults to -Location. Use it when App Service reports 'No available instances'.
    [string] $AppServiceLocation,
    # F1 is free and works on Free Trial (B1 quota there is 0); B1 adds Always On for the recurring SLA job.
    [ValidateSet('F1', 'B1', 'B2', 'S1', 'P0v3')] [string] $AppServiceSku = 'F1',
    # Static Web Apps exist only in westeurope, centralus, eastus2, westus2, eastasia. The site itself is served globally.
    [ValidateSet('westeurope', 'centralus', 'eastus2', 'westus2', 'eastasia')] [string] $StaticWebAppLocation = 'eastus2',
    [string] $SqlAdminPassword,
    [string] $SqlAppPassword,
    [string] $JwtSigningKey,
    [string] $AutoMapperLicenseKey = '',
    # Print the GitHub variables and secrets instead of setting them with gh (e.g. when the signed-in account is a
    # collaborator: on a personal repository only the owner can manage Actions secrets).
    [switch] $PrintGitHubSettings,
    # Numeric GitHub ids for the immutable OIDC subject format; read with gh when omitted.
    [string] $GitHubOwnerId,
    [string] $GitHubRepoId
)

$ErrorActionPreference = 'Stop'

function New-Secret([int] $length) {
    # Letters, digits, '-' and '_' only: safe in connection strings, SQL literals and the Windows command line.
    $chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789-_'.ToCharArray()
    $bytes = New-Object byte[] $length
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $body = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
    return "Aa1-$body" # upper, lower and digit: meets SQL Server complexity rules
}

function Invoke-Az {
    $output = & az @args
    # Only the command name goes into the error: the arguments may hold secrets.
    if ($LASTEXITCODE -ne 0) { throw "az $($args[0]) $($args[1]) failed with exit code $LASTEXITCODE (see the az output above)" }
    return $output
}

if (-not $SqlAdminPassword) { $SqlAdminPassword = New-Secret 28 }
if (-not $SqlAppPassword) { $SqlAppPassword = New-Secret 28 }
if (-not $JwtSigningKey) { $JwtSigningKey = New-Secret 48 }

Write-Host "==> Subscription and resource group"
Invoke-Az account set --subscription $SubscriptionId | Out-Null
if ((Invoke-Az group exists --name $ResourceGroup) -eq 'true') {
    Write-Host "Resource group $ResourceGroup already exists; resources go to $Location."
}
else {
    Invoke-Az group create --name $ResourceGroup --location $Location --output none
}

Write-Host "==> Deploying infra/main.bicep (takes a few minutes)"
# Parameters go through a temporary file, never the command line: az.cmd passes arguments through cmd.exe,
# which mangles characters such as % and !, and command lines end up in error messages and process lists.
$parametersFile = Join-Path ([System.IO.Path]::GetTempPath()) "claims-deploy-$([guid]::NewGuid().ToString('N')).json"
$parameters = @{
    namePrefix           = @{ value = $NamePrefix }
    location             = @{ value = $Location }
    appServiceLocation   = @{ value = $(if ($AppServiceLocation) { $AppServiceLocation } else { $Location }) }
    staticWebAppLocation = @{ value = $StaticWebAppLocation }
    appServiceSku        = @{ value = $AppServiceSku }
    sqlAdminPassword     = @{ value = $SqlAdminPassword }
    sqlAppPassword       = @{ value = $SqlAppPassword }
    jwtSigningKey        = @{ value = $JwtSigningKey }
    autoMapperLicenseKey = @{ value = $AutoMapperLicenseKey }
}
[System.IO.File]::WriteAllText($parametersFile, (@{
    '$schema'      = 'https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#'
    contentVersion = '1.0.0.0'
    parameters     = $parameters
} | ConvertTo-Json -Depth 5))
try {
    $deployment = Invoke-Az deployment group create `
        --resource-group $ResourceGroup `
        --template-file (Join-Path $PSScriptRoot 'main.bicep') `
        --parameters "@$parametersFile" `
        --query properties.outputs --output json | ConvertFrom-Json
}
finally {
    Remove-Item $parametersFile -Force -ErrorAction SilentlyContinue
}

$apiName = $deployment.apiName.value
$sqlServer = $deployment.sqlServerName.value

Write-Host "==> GitHub Actions identity (OIDC)"
$appName = "github-$($GitHubRepo.Replace('/', '-'))-deploy"
$appId = Invoke-Az ad app list --display-name $appName --query '[0].appId' --output tsv
if (-not $appId) {
    $appId = Invoke-Az ad app create --display-name $appName --query appId --output tsv
    Invoke-Az ad sp create --id $appId --output none
}

$existing = Invoke-Az ad app federated-credential list --id $appId --query '[].name' --output json | ConvertFrom-Json
# GitHub sends either the classic subject (repo:owner/name:...) or, for repositories using immutable IDs,
# repo:owner@<ownerId>/name@<repoId>:... Register both so either one is accepted.
if ((-not $GitHubOwnerId -or -not $GitHubRepoId) -and (Get-Command gh -ErrorAction SilentlyContinue)) {
    $ids = gh api "repos/$GitHubRepo" --jq '[.owner.id, .id] | @tsv' 2>$null
    if ($LASTEXITCODE -eq 0 -and $ids) { $GitHubOwnerId, $GitHubRepoId = ($ids -split "`t") }
}
$owner, $repoName = $GitHubRepo.Split('/')
$credentials = @(
    @{ name = 'main-branch'; subject = "repo:${GitHubRepo}:ref:refs/heads/main" },
    @{ name = 'production-environment'; subject = "repo:${GitHubRepo}:environment:production" }
)
if ($GitHubOwnerId -and $GitHubRepoId) {
    $immutable = "repo:${owner}@${GitHubOwnerId}/${repoName}@${GitHubRepoId}"
    $credentials += @(
        @{ name = 'main-branch-ids'; subject = "${immutable}:ref:refs/heads/main" },
        @{ name = 'production-environment-ids'; subject = "${immutable}:environment:production" }
    )
}
else {
    Write-Warning "GitHub owner/repository ids unknown; only classic OIDC subjects registered. If azure/login reports 'No matching federated identity record', rerun with -GitHubOwnerId and -GitHubRepoId (shown in the azure/login log)."
}
foreach ($credential in $credentials) {
    if ($existing -notcontains $credential.name) {
        $file = New-TemporaryFile
        @{
            name      = $credential.name
            issuer    = 'https://token.actions.githubusercontent.com'
            subject   = $credential.subject
            audiences = @('api://AzureADTokenExchange')
        } | ConvertTo-Json | Set-Content -Path $file -Encoding utf8
        Invoke-Az ad app federated-credential create --id $appId --parameters "@$file" --output none
        Remove-Item $file
    }
}

$scope = Invoke-Az group show --name $ResourceGroup --query id --output tsv
Invoke-Az role assignment create --assignee $appId --role Contributor --scope $scope --output none

$tenantId = Invoke-Az account show --query tenantId --output tsv

$variables = [ordered]@{
    AZURE_RESOURCE_GROUP   = $ResourceGroup
    AZURE_WEBAPP_NAME      = $apiName
    AZURE_SQL_SERVER       = $sqlServer
    AZURE_SQL_DATABASE     = $deployment.sqlDatabaseName.value
    AZURE_SQL_ADMIN_LOGIN  = $deployment.sqlAdminLogin.value
    AZURE_STATIC_WEB_APP   = $deployment.staticWebAppName.value
}
$secrets = [ordered]@{
    AZURE_CLIENT_ID          = $appId
    AZURE_TENANT_ID          = $tenantId
    AZURE_SUBSCRIPTION_ID    = $SubscriptionId
    AZURE_SQL_ADMIN_PASSWORD = $SqlAdminPassword
    AZURE_SQL_APP_PASSWORD   = $SqlAppPassword
}

Write-Host "==> GitHub repository settings"
$gh = Get-Command gh -ErrorAction SilentlyContinue
if ($gh -and -not $PrintGitHubSettings) {
    $failed = @()
    foreach ($item in $variables.GetEnumerator()) {
        gh variable set $item.Key --repo $GitHubRepo --body $item.Value
        if ($LASTEXITCODE -ne 0) { $failed += $item.Key }
    }
    foreach ($item in $secrets.GetEnumerator()) {
        gh secret set $item.Key --repo $GitHubRepo --body $item.Value
        if ($LASTEXITCODE -ne 0) { $failed += $item.Key }
    }
    if ($failed.Count -gt 0) {
        throw "Could not set $($failed -join ', ') on $GitHubRepo. Check that the repository exists and that 'gh auth status' shows an account with admin rights on it, then run this script again with the same -GitHubRepo."
    }
    Write-Host "Variables and secrets set on $GitHubRepo."
}
else {
    Write-Host "Add these in https://github.com/$GitHubRepo/settings/secrets/actions (Secrets and Variables tabs):"
    Write-Host "`nVariables:"; $variables.GetEnumerator() | ForEach-Object { Write-Host "  $($_.Key) = $($_.Value)" }
    Write-Host "`nSecrets (shown once, keep them safe):"; $secrets.GetEnumerator() | ForEach-Object { Write-Host "  $($_.Key) = $($_.Value)" }
}

Write-Host "`nDone."
Write-Host "  API (after the first deployment): $($deployment.apiUrl.value)/swagger"
Write-Host "  Front end:                        $($deployment.frontEndUrl.value)"
Write-Host "  Key Vault:                        $($deployment.keyVaultName.value)"
Write-Host "Push to main (or run 'Deploy backend to Azure' by hand) to deploy."

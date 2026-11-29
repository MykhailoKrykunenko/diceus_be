// Azure resources for the Claims Module (assessment 3.8):
//   App Service (API, Linux, .NET 9), Azure SQL, Blob Storage, Key Vault, Static Web App (front end).
// Secrets live in Key Vault and reach the API as Key Vault references; the API reaches Key Vault and
// Blob Storage with its managed identity, so no storage keys exist anywhere in configuration.
//
// Deploy with infra/setup-azure.ps1 (first time) or:
//   az deployment group create -g <rg> -f infra/main.bicep -p namePrefix=<prefix> sqlAdminPassword=... sqlAppPassword=... jwtSigningKey=...

targetScope = 'resourceGroup'

@description('Short lowercase prefix for resource names, e.g. diceus-claims. Must make the names globally unique.')
@minLength(3)
@maxLength(16)
param namePrefix string

param location string = resourceGroup().location

@description('Region of the App Service plan and API. Defaults to location; set it when App Service has no capacity there.')
param appServiceLocation string = location

@description('Static Web Apps are offered in a few regions only.')
@allowed(['westeurope', 'centralus', 'eastus2', 'westus2', 'eastasia'])
param staticWebAppLocation string = 'eastus2'

@description('F1 (Free) works on Free Trial subscriptions, but has no Always On: the app sleeps after ~20 idle minutes, so the recurring SLA job only runs while it is awake. B1 is the cheapest tier with Always On.')
@allowed(['F1', 'B1', 'B2', 'S1', 'P0v3'])
param appServiceSku string = 'F1'

var isFreeTier = appServiceSku == 'F1'

@description('Basic (5 DTU) is enough for the assessment.')
param sqlDatabaseSku string = 'Basic'

param sqlAdminLogin string = 'claimsadmin'

@secure()
@description('Password of the SQL server administrator. Used only by the deployment pipeline to run migrations.')
param sqlAdminPassword string

@secure()
@description('Password of the claims_app database user the API connects as (no DDL beyond Hangfire, no UPDATE/DELETE on the audit log).')
param sqlAppPassword string

@secure()
@description('HMAC key for the mock JWTs, at least 32 characters.')
param jwtSigningKey string

@secure()
@description('Optional AutoMapper Community licence key.')
param autoMapperLicenseKey string = ''

@description('Tenant used when a token has no org claim: the organisation seeded by the migrations.')
param defaultOrganisationId string = '6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'

var suffix = uniqueString(resourceGroup().id)
var names = {
  plan: '${namePrefix}-plan'
  api: '${namePrefix}-api-${take(suffix, 6)}'
  sqlServer: '${namePrefix}-sql-${take(suffix, 6)}'
  sqlDatabase: 'ClaimsModule'
  storage: take('st${toLower(replace(namePrefix, '-', ''))}${suffix}', 24)
  keyVault: take('${namePrefix}-kv-${suffix}', 24)
  staticWebApp: '${namePrefix}-web'
}
var appSqlUser = 'claims_app'

// Built-in role definition ids
var roles = {
  keyVaultSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  storageBlobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
}

// ---------------------------------------------------------------- storage (documents)

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: names.storage
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false // only Entra ID; SAS links are user delegation SAS
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource documentsContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'claim-documents'
  properties: { publicAccess: 'None' }
}

// ---------------------------------------------------------------- Azure SQL

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: names.sqlServer
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

// 0.0.0.0 - 0.0.0.0 means "Allow Azure services" (the App Service). The pipeline opens its own IP temporarily.
resource sqlAllowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: names.sqlDatabase
  location: location
  sku: { name: sqlDatabaseSku }
  properties: { collation: 'SQL_Latin1_General_CP1_CI_AS' }
}

// ---------------------------------------------------------------- Key Vault (secrets)

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: names.keyVault
  location: location
  properties: {
    tenantId: subscription().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

resource secretDb 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ClaimsDb'
  properties: {
    value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${names.sqlDatabase};User ID=${appSqlUser};Password=${sqlAppPassword};Encrypt=True;TrustServerCertificate=False;Connection Timeout=30'
  }
}

resource secretJwt 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'JwtSigningKey'
  properties: { value: jwtSigningKey }
}

resource secretAutoMapper 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = if (!empty(autoMapperLicenseKey)) {
  parent: keyVault
  name: 'AutoMapperLicenseKey'
  properties: { value: autoMapperLicenseKey }
}

// ---------------------------------------------------------------- front end

resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: names.staticWebApp
  location: staticWebAppLocation
  sku: { name: 'Free', tier: 'Free' }
  properties: {}
}

// ---------------------------------------------------------------- API (App Service)

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: names.plan
  location: appServiceLocation
  kind: 'linux'
  sku: isFreeTier ? { name: 'F1', tier: 'Free' } : { name: appServiceSku }
  properties: { reserved: true }
}

resource api 'Microsoft.Web/sites@2023-12-01' = {
  name: names.api
  location: appServiceLocation
  kind: 'app,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|9.0'
      // Always On and App Service health checks are not available on the Free tier.
      alwaysOn: !isFreeTier
      healthCheckPath: isFreeTier ? null : '/health'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
      appSettings: concat([
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'ConnectionStrings__ClaimsDb', value: '@Microsoft.KeyVault(SecretUri=${secretDb.properties.secretUri})' }
        { name: 'Jwt__SigningKey', value: '@Microsoft.KeyVault(SecretUri=${secretJwt.properties.secretUri})' }
        { name: 'Tenancy__DefaultOrganisationId', value: defaultOrganisationId }
        { name: 'Storage__Provider', value: 'AzureBlob' }
        { name: 'Storage__ContainerName', value: documentsContainer.name }
        { name: 'Storage__AzureBlob__AccountUrl', value: storage.properties.primaryEndpoints.blob }
        { name: 'BackgroundJobs__Enabled', value: 'true' }
        { name: 'Cors__Origins__0', value: 'https://${staticWebApp.properties.defaultHostname}' }
        { name: 'Cors__Origins__1', value: 'http://localhost:4200' }
      ], empty(autoMapperLicenseKey) ? [] : [
        { name: 'AutoMapper__LicenseKey', value: '@Microsoft.KeyVault(SecretUri=${secretAutoMapper!.properties.secretUri})' }
      ])
    }
  }
}

// The API reads its secrets with its managed identity...
resource apiKeyVaultAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, api.id, roles.keyVaultSecretsUser)
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.keyVaultSecretsUser)
    principalId: api.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ...and reads/writes documents and signs user delegation SAS links with it.
resource apiBlobAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, api.id, roles.storageBlobDataContributor)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
    principalId: api.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

output apiName string = api.name
output apiUrl string = 'https://${api.properties.defaultHostName}'
output sqlServerName string = sqlServer.name
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output sqlDatabaseName string = names.sqlDatabase
output sqlAdminLogin string = sqlAdminLogin
output keyVaultName string = keyVault.name
output storageAccountName string = storage.name
output staticWebAppName string = staticWebApp.name
output frontEndUrl string = 'https://${staticWebApp.properties.defaultHostname}'

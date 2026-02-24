targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('Name of the environment (used for resource naming)')
param environmentName string

@minLength(1)
@description('Primary location for all resources')
param location string

@description('Azure OpenAI model deployment name')
param openAIDeploymentName string = 'gpt-4o-mini'

@description('Slack signing secret for verifying slash command requests')
@secure()
param slackSigningSecret string = ''

@description('Slack bot token for posting messages via the Web API')
@secure()
param slackBotToken string = ''

@description('Azure OpenAI model name')
param openAIModelName string = 'gpt-4o-mini'

@description('Azure OpenAI model version')
param openAIModelVersion string = '2024-07-18'

var abbrs = loadJsonContent('./abbreviations.json')
var resourceToken = toLower(uniqueString(subscription().id, environmentName, location))
var tags = { 'azd-env-name': environmentName }

// ---------------------------------------------------------------------------
// Resource Group
// ---------------------------------------------------------------------------
resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: '${abbrs.resourcesResourceGroups}${environmentName}'
  location: location
  tags: tags
}

// ---------------------------------------------------------------------------
// Managed Identity (used by Function App to access OpenAI & Storage)
// ---------------------------------------------------------------------------
module identity 'modules/identity.bicep' = {
  name: 'identity'
  scope: rg
  params: {
    name: '${abbrs.managedIdentityUserAssignedIdentities}${resourceToken}'
    location: location
    tags: tags
  }
}

// ---------------------------------------------------------------------------
// Azure Storage (for Functions runtime + Durable state)
// ---------------------------------------------------------------------------
module storage 'modules/storage.bicep' = {
  name: 'storage'
  scope: rg
  params: {
    name: '${abbrs.storageStorageAccounts}${resourceToken}'
    location: location
    tags: tags
    principalId: identity.outputs.principalId
  }
}

// ---------------------------------------------------------------------------
// Azure OpenAI
// ---------------------------------------------------------------------------
module openAI 'modules/openai.bicep' = {
  name: 'openai'
  scope: rg
  params: {
    name: '${abbrs.cognitiveServicesAccounts}${resourceToken}'
    location: location
    tags: tags
    deploymentName: openAIDeploymentName
    modelName: openAIModelName
    modelVersion: openAIModelVersion
    principalId: identity.outputs.principalId
  }
}

// ---------------------------------------------------------------------------
// Durable Task Scheduler
// ---------------------------------------------------------------------------
module dts 'modules/durable-task-scheduler.bicep' = {
  name: 'dts'
  scope: rg
  params: {
    name: 'dts-${resourceToken}'
    location: location
    tags: tags
  }
}

// ---------------------------------------------------------------------------
// Azure Functions (Flex Consumption)
// ---------------------------------------------------------------------------
module functionApp 'modules/function-app.bicep' = {
  name: 'functionApp'
  scope: rg
  params: {
    name: '${abbrs.webSitesFunctions}${resourceToken}'
    location: location
    tags: tags
    identityId: identity.outputs.identityId
    identityClientId: identity.outputs.clientId
    storageAccountName: storage.outputs.name
    openAIEndpoint: openAI.outputs.endpoint
    openAIDeploymentName: openAIDeploymentName
    dtsEndpoint: dts.outputs.endpoint
    dtsTaskHubName: 'default'
    slackSigningSecret: slackSigningSecret
    slackBotToken: slackBotToken
  }
}

// ---------------------------------------------------------------------------
// Outputs (used by azd)
// ---------------------------------------------------------------------------
output AZURE_RESOURCE_GROUP string = rg.name
output AZURE_FUNCTION_NAME string = functionApp.outputs.name
output AZURE_OPENAI_ENDPOINT string = openAI.outputs.endpoint
output AZURE_OPENAI_DEPLOYMENT string = openAIDeploymentName
output DTS_NAME string = dts.outputs.name

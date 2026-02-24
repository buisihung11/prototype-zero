@description('Name of the Function App')
param name string

@description('Location for the resource')
param location string

@description('Tags for the resource')
param tags object = {}

@description('Resource ID of the user-assigned managed identity')
param identityId string

@description('Client ID of the user-assigned managed identity')
param identityClientId string

@description('Name of the storage account')
param storageAccountName string

@description('Azure OpenAI endpoint')
param openAIEndpoint string

@description('Azure OpenAI deployment name')
param openAIDeploymentName string

@description('Durable Task Scheduler endpoint')
param dtsEndpoint string

@description('Durable Task Scheduler task hub name')
param dtsTaskHubName string

@description('Slack signing secret used to verify incoming slash command requests')
@secure()
param slackSigningSecret string = ''

@description('Slack bot token used to post messages via the Web API')
@secure()
param slackBotToken string = ''

var abbrs = loadJsonContent('../abbreviations.json')

// Flex Consumption hosting plan
resource hostingPlan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: '${abbrs.webServerFarms}${name}'
  location: location
  tags: tags
  sku: {
    tier: 'FlexConsumption'
    name: 'FC1'
  }
  kind: 'functionapp'
  properties: {
    reserved: true
  }
}

resource functionApp 'Microsoft.Web/sites@2024-04-01' = {
  name: name
  location: location
  tags: union(tags, { 'azd-service-name': 'api' })
  kind: 'functionapp,linux'
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identityId}': {}
    }
  }
  properties: {
    serverFarmId: hostingPlan.id
    httpsOnly: true
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: 'https://${storageAccountName}.blob.${environment().suffixes.storage}/deployments'
          authentication: {
            type: 'UserAssignedIdentity'
            userAssignedIdentityResourceId: identityId
          }
        }
      }
      scaleAndConcurrency: {
        maximumInstanceCount: 100
        instanceMemoryMB: 2048
      }
      runtime: {
        name: 'dotnet-isolated'
        version: '9.0'
      }
    }
    siteConfig: {
      appSettings: [
        { name: 'AzureWebJobsStorage__accountName', value: storageAccountName }
        { name: 'AzureWebJobsStorage__credential', value: 'managedidentity' }
        { name: 'AzureWebJobsStorage__clientId', value: identityClientId }
        { name: 'AZURE_CLIENT_ID', value: identityClientId }
        { name: 'AZURE_OPENAI_ENDPOINT', value: openAIEndpoint }
        { name: 'AZURE_OPENAI_DEPLOYMENT', value: openAIDeploymentName }
        { name: 'TASKHUB_NAME', value: dtsTaskHubName }
        {
          name: 'extensions__durableTask__storageProvider__schedulerConnectionString'
          value: 'Endpoint=${dtsEndpoint};Authentication=ManagedIdentity;ClientId=${identityClientId}'
        }
        {
          name: 'extensions__durableTask__hubName'
          value: dtsTaskHubName
        }
        { name: 'SLACK_SIGNING_SECRET', value: slackSigningSecret }
        { name: 'SLACK_BOT_TOKEN', value: slackBotToken }
      ]
    }
  }
}

output name string = functionApp.name
output uri string = 'https://${functionApp.properties.defaultHostName}'

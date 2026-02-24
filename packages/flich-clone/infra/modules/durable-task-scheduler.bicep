@description('Name of the Durable Task Scheduler')
param name string

@description('Location for the resource')
param location string

@description('Tags for the resource')
param tags object = {}

resource scheduler 'Microsoft.DurableTask/schedulers@2025-04-01-preview' = {
  name: name
  location: location
  tags: tags
  sku: {
    name: 'Consumption'
  }
}

resource taskHub 'Microsoft.DurableTask/schedulers/taskHubs@2025-04-01-preview' = {
  parent: scheduler
  name: 'default'
}

output name string = scheduler.name
output endpoint string = scheduler.properties.endpoint

import * as pulumi from '@pulumi/pulumi'
import * as path from 'path'

export const rootDir = path.dirname(path.dirname(__dirname))

const stack = pulumi.getStack()
if (stack !== 'dev' && stack !== 'prod') throw new Error(`Unsupported Blog stack: ${stack}`)

export const staging = stack === 'dev'
export const identifier = staging ? 'andymeier-dev' : 'andymeier'
export const hostname = staging ? 'andymeier.net' : 'andymeier.dev'

const blogConfig = new pulumi.Config('andymeier')
export const revision = blogConfig.get('revision')
export const promotedDigest = blogConfig.get('imageDigest')
if (staging && (revision ? !/^[a-f0-9]{40}$/.test(revision) : !pulumi.runtime.isDryRun())) {
    throw new Error('Staging requires the source commit SHA')
}
if (!staging && (promotedDigest ? !/^sha256:[a-f0-9]{64}$/.test(promotedDigest) : !pulumi.runtime.isDryRun())) {
    throw new Error('Production requires a sha256 digest from the reviewed staging release')
}

const rawDockerConfig = new pulumi.Config('docker')

export const dockerConfig = {
    registryUri: rawDockerConfig.require('registryUri'),
    registryAccessToken: rawDockerConfig.requireSecret('registryAccessToken'),
}

const rawCloudflareConfig = new pulumi.Config('cloudflare')

export const cloudflareConfig = {
    accountId: rawCloudflareConfig.require('accountId'),
    apiToken: rawCloudflareConfig.requireSecret('apiToken'),
    cloudflaredVersion: '2026.7.3'
}

const rawK8sConfig = new pulumi.Config('k8s')

export const stagingAccess = staging ? {
    zoneId: rawCloudflareConfig.require('zoneId'),
    teamName: rawCloudflareConfig.require('teamName'),
    identityProviderId: rawCloudflareConfig.require('googleAccessIdentityProviderId'),
    policyId: rawCloudflareConfig.require('allowAdminsAccessPolicyId'),
} : undefined

export const k8sConfig = {
    namespace: rawK8sConfig.require('namespace')
}

const rawOpenTelemetryConfig = new pulumi.Config('openTelemetry')

export const openTelemetryConfig = {
    endpoint: rawOpenTelemetryConfig.require('endpoint'),
    publicEndpoint: rawOpenTelemetryConfig.require('publicEndpoint'),
}

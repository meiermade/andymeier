import * as cloudflare from '@pulumi/cloudflare'
import { provider } from './provider'
import * as config from '../config'

export const andymeierTunnel = new cloudflare.ZeroTrustTunnelCloudflared(config.identifier, {
    accountId: config.cloudflareConfig.accountId,
    name: config.identifier,
    configSrc: 'cloudflare'
}, { provider, deleteBeforeReplace: true })

const access = config.stagingAccess
const stagingApp = access ? new cloudflare.ZeroTrustAccessApplication(config.identifier, {
    accountId: config.cloudflareConfig.accountId,
    name: 'Andy Meier Blog staging',
    domain: config.hostname,
    type: 'self_hosted',
    allowedIdps: [access.identityProviderId],
    policies: [{ id: access.policyId, precedence: 1 }],
}, { provider }) : undefined

export const tunnelConfig = new cloudflare.ZeroTrustTunnelCloudflaredConfig(config.identifier, {
    accountId: config.cloudflareConfig.accountId,
    tunnelId: andymeierTunnel.id,
    source: 'cloudflare',
    config: {
        ingresses: [
            {
                hostname: config.hostname,
                service: 'http://localhost:5000',
                ...(access && stagingApp ? { originRequest: {
                    access: { required: true, audTags: [stagingApp.aud], teamName: access.teamName },
                } } : {}),
            },
            {
                service: 'http_status:404'
            }
        ]
    }
}, { provider })

export const tunnelHostname = andymeierTunnel.id.apply(id => `${id}.cfargotunnel.com`)

const tunnelTokenRes = cloudflare.getZeroTrustTunnelCloudflaredTokenOutput({
    accountId: config.cloudflareConfig.accountId,
    tunnelId: andymeierTunnel.id
}, { provider })

export const tunnelToken = tunnelTokenRes.token

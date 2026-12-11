import * as cloudflare from '@pulumi/cloudflare'
import { tunnelConfig, tunnelHostname } from './tunnel'
import { provider } from './provider'
import { andymeierZone } from './zone'
import * as config from '../config'

export const andymeier = new cloudflare.DnsRecord(config.identifier, {
    name: '@',
    zoneId: andymeierZone.id,
    type: 'CNAME',
    content: tunnelHostname,
    proxied: true,
    ttl: 1
}, { provider, dependsOn: config.staging ? tunnelConfig : undefined })

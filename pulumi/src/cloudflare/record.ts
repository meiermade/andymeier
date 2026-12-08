import * as cloudflare from '@pulumi/cloudflare'
import { tunnelConfig, tunnelHostname } from './tunnel'
import { provider } from './provider'
import { andymeierZone, andrewmeierZone } from './zone'
import * as config from '../config'

export const andymeier = new cloudflare.DnsRecord(config.identifier, {
    name: '@',
    zoneId: andymeierZone.id,
    type: 'CNAME',
    content: tunnelHostname,
    proxied: true,
    ttl: 1
}, { provider, dependsOn: config.staging ? tunnelConfig : undefined })

if (andrewmeierZone) {
    // Proxied placeholder addresses let Cloudflare intercept requests for redirects.
    for (const [suffix, name] of [['root', '@'], ['www', 'www']]) {
        new cloudflare.DnsRecord(`${config.identifier}-andrewmeier-${suffix}`, {
            name,
            zoneId: andrewmeierZone.id,
            type: 'A',
            content: '192.0.2.1',
            proxied: true,
            ttl: 1
        }, { provider })
    }
}

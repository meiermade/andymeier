import * as pulumi from '@pulumi/pulumi'
import './src/cloudflare'
import './src/docker'
import './src/k8s'
import { legacyRedirectRoot, legacyRedirectWww } from './src/cloudflare/record'
import { legacyRedirectRuleset } from './src/cloudflare/redirect'
import { andrewmeierZone } from './src/cloudflare/zone'

// Non-secret provider identifiers for Platform Infrastructure to adopt in place.
export const legacyRedirectResources = pulumi.unsecret(pulumi.all({
    zoneId: andrewmeierZone.id,
    rootRecordId: legacyRedirectRoot.id,
    wwwRecordId: legacyRedirectWww.id,
    rulesetId: legacyRedirectRuleset.id,
}))

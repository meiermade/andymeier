import * as cloudflare from '@pulumi/cloudflare'
import { provider } from './provider'
import * as config from '../config'

const getZone = (name: string) =>
    cloudflare.getZoneOutput({
        filter: {
            account: {
                id: config.cloudflareConfig.accountId
            },
            name
        }
    }, { provider })

export const andymeierZone = config.stagingAccess
    ? { id: config.stagingAccess.zoneId }
    : getZone('andymeier.dev')
export const andrewmeierZone = config.staging ? undefined : getZone('andrewmeier.dev')

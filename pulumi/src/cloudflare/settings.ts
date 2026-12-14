import * as cloudflare from '@pulumi/cloudflare'
import * as config from '../config'
import { provider } from './provider'
import { andymeierZone } from './zone'

// Staging uses the Blog's unknown-country opt-in policy regardless of visitor location.
new cloudflare.ZoneSetting(`${config.identifier}-ip-geolocation`, {
    zoneId: andymeierZone.id,
    settingId: 'ip_geolocation',
    value: config.staging ? 'off' : 'on',
}, { provider })

import * as pulumi from '@pulumi/pulumi'
import * as dockerBuild from '@pulumi/docker-build'
import * as path from 'path'
import * as config from '../config'
import { provider } from './provider'

const registryUri = config.dockerConfig.registryUri
const registryHost = registryUri.split('/')[0]

const repository = `${registryUri}/andymeier-blog`
const image = config.staging ? new dockerBuild.Image(config.identifier, {
    tags: [`${repository}:${config.revision ?? 'preview'}`],
    buildOnPreview: false,
    context: {
        location: path.join(config.rootDir, 'app')
    },
    platforms: [
        dockerBuild.Platform.Linux_amd64
    ],
    push: true,
    registries: [{
        address: registryHost,
        username: 'oauth2accesstoken',
        password: config.dockerConfig.registryAccessToken,
    }],
}, { provider, retainOnDelete: true }) : undefined

export const imageRef = image
    ? pulumi.interpolate`${repository}@${image.digest}`
    : `${repository}@${config.promotedDigest ?? `sha256:${'0'.repeat(64)}`}`

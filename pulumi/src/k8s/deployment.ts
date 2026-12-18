import * as k8s from '@pulumi/kubernetes'
import { provider } from './provider'
import * as image from '../docker/image'
import * as config from '../config'
import * as tunnel from '../cloudflare/tunnel'

// The new deployer cannot manage the legacy namespace. Keep its connector live
// until public requests have been verified on the new workload.
const legacy = !config.staging && config.k8sConfig.namespace === 'andymeier'
const options = { provider, retainOnDelete: legacy }
const target = config.staging ? 'andymeier-dev' : 'andymeier-prod'
if (!legacy && config.k8sConfig.namespace !== target) {
    throw new Error(`Expected Blog namespace ${target}`)
}

// Give the new resources distinct Pulumi identities, not in-place namespace replacements.
const suffix = config.staging || legacy ? '' : '-prod'

const cloudflaredSecret = new k8s.core.v1.Secret(`cloudflared${suffix}`, {
    metadata: {
        name: 'cloudflared',
        namespace: config.k8sConfig.namespace
    },
    stringData: {
        TUNNEL_TOKEN: tunnel.tunnelToken,
        TUNNEL_METRICS: '0.0.0.0:2000'
    }
}, options)

const labels = { 'app.kubernetes.io/name': 'app' }

const podSecurityContext: k8s.types.input.core.v1.PodSecurityContext = {
    runAsNonRoot: true,
    seccompProfile: {
        type: 'RuntimeDefault'
    }
}

const containerSecurityContext: k8s.types.input.core.v1.SecurityContext = {
    allowPrivilegeEscalation: false,
    capabilities: {
        drop: ['ALL']
    }
}

const health = { path: '/health', port: 5000 }
const app: k8s.types.input.core.v1.Container = {
    name: 'app',
    image: image.imageRef,
    securityContext: containerSecurityContext,
    imagePullPolicy: 'IfNotPresent',
    env: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: config.staging ? 'Staging' : 'Production' },
        { name: 'SERVER_URL', value: 'http://0.0.0.0:5000' },
        { name: 'OTEL_EXPORTER_OTLP_ENDPOINT', value: config.openTelemetryConfig.endpoint },
        { name: 'ANALYTICS_ENABLED', value: 'true' },
        { name: 'PUBLIC_OTEL_EXPORTER_OTLP_ENDPOINT', value: config.openTelemetryConfig.publicEndpoint },
    ],
    resources: {
        requests: { cpu: '25m', memory: '64Mi' },
        limits: { cpu: '250m', memory: '256Mi' },
    },
    livenessProbe: { httpGet: health, initialDelaySeconds: 5 },
    readinessProbe: { httpGet: health, initialDelaySeconds: 5 },
}

const deployment = new k8s.apps.v1.Deployment(`app${suffix}`, {
    metadata: {
        name: 'app',
        namespace: config.k8sConfig.namespace
    },
    spec: {
        replicas: 1,
        selector: { matchLabels: labels },
        template: {
            metadata: { labels: labels },
            spec: {
                securityContext: podSecurityContext,
                // A connector can receive public traffic immediately, independently of Pod readiness.
                // Start the Blog first and keep it running until cloudflared exits.
                initContainers: legacy ? undefined : [{
                    ...app,
                    restartPolicy: 'Always',
                    startupProbe: { httpGet: health, periodSeconds: 2, failureThreshold: 30 },
                }],
                containers: [
                    ...(legacy ? [app] : []),
                    {
                        name: 'cloudflared',
                        image: `cloudflare/cloudflared:${config.cloudflareConfig.cloudflaredVersion}`,
                        securityContext: containerSecurityContext,
                        args: [
                            'tunnel',
                            '--no-autoupdate',
                            'run'
                        ],
                        envFrom: [{ secretRef: { name: cloudflaredSecret.metadata.name } }],
                        resources: {
                            requests: { cpu: '10m', memory: '32Mi' },
                            limits: { cpu: '100m', memory: '128Mi' },
                        },
                        readinessProbe: legacy ? undefined : { httpGet: { path: '/ready', port: 2000 } },
                        livenessProbe: {
                            httpGet: { path: '/ready', port: 2000 },
                            failureThreshold: 1,
                            initialDelaySeconds: 10,
                            periodSeconds: 10
                        }
                    }
                ]
            }
        }
    }
}, { ...options, dependsOn: cloudflaredSecret })

new k8s.core.v1.Service(`app${suffix}`, {
    metadata: {
        name: 'app',
        namespace: config.k8sConfig.namespace
    },
    spec: {
        type: 'ClusterIP',
        selector: labels,
        ports: [{
            name: 'http',
            port: 80,
            targetPort: 5000
        }]
    }
}, { ...options, dependsOn: deployment })

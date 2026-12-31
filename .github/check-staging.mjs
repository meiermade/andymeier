import { execFileSync } from 'node:child_process'

const read = (...args) => JSON.parse(execFileSync('pulumi', ['env', ...args], { stdio: ['ignore', 'pipe', 'ignore'] }))

try {
  const config = read('open', 'meiermade/andymeier/prod', '--format', 'detailed').value.pulumiConfig.value
  const image = config['andymeier:image']
  const revision = config['andymeier:revision']
  if (revision.secret || revision.unknown || !/^(?!0+$)[a-f0-9]{40}$/.test(revision.value)) throw Error()
  if (image.secret || image.unknown || !/^[a-z0-9./_-]+\/andymeier-blog@sha256:(?!0+$)[a-f0-9]{64}$/.test(image.value)) throw Error()

  const { metadata, spec, status } = read('run', 'meiermade/andymeier/dev', '--', 'kubectl', 'get', 'deployment/app', '-n', 'andymeier-dev', '-o', 'json')
  const counts = ['replicas', 'updatedReplicas', 'readyReplicas', 'availableReplicas']
  if (metadata.deletionTimestamp || !metadata.generation || status.observedGeneration !== metadata.generation ||
      !(spec.replicas > 0) || counts.some(key => status[key] !== spec.replicas)) throw Error()
  if (spec.template.spec.initContainers.find(c => c.name === 'app')?.image !== image.value) throw Error()
  console.log(`image=${image.value}\nrevision=${revision.value}`)
} catch {
  console.error('Cannot verify a fully ready staging Blog matching production ESC.')
  process.exitCode = 1
}

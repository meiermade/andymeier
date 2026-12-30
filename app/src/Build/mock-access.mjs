// WatchAdmin only. Each run has its own signing key; neither the gateway nor the
// private key is shipped in the Admin image.
import { generateKeyPairSync, sign } from 'node:crypto'
import { createServer, request } from 'node:http'

const { privateKey, publicKey } = generateKeyPairSync('rsa', { modulusLength: 2048 })
const issuer = 'http://127.0.0.1:5391'
const key = { ...publicKey.export({ format: 'jwk' }), kid: 'watch', alg: 'RS256', use: 'sig' }
const people = new Map([
    ['andrew', 'andrew@meiermade.com'], ['benji', 'benji@meiermade.com'],
    ['minnie', 'minnie@meiermade.com'], ['other', 'other@example.invalid'],
])
const encode = data => Buffer.from(JSON.stringify(data)).toString('base64url')
function assertion(sub, aud) {
    const iat = Math.floor(Date.now() / 1000)
    const payload = { iss: issuer, aud: [aud], sub, email: people.get(sub), iat, exp: iat + 300 }
    const data = `${encode({ alg: key.alg, kid: key.kid, typ: 'JWT' })}.${encode(payload)}`
    return `${data}.${sign('RSA-SHA256', Buffer.from(data), privateKey).toString('base64url')}`
}

for (const [port, audience] of [[5391, 'local-admin'], [5392, 'local-api']]) {
    const host = `127.0.0.1:${port}`
    const cookie = `watch-${audience}`
    createServer((req, res) => {
        res.setHeader('Cache-Control', 'no-store')
        res.setHeader('Content-Security-Policy', "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; form-action 'self'")
        if (req.headers.host !== host || !req.url.startsWith('/') || req.url.startsWith('//')) return res.writeHead(400).end()
        if (port === 5391 && req.url === '/cdn-cgi/access/certs') {
            return res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({ keys: [key] }))
        }
        const setUser = name => res.writeHead(303, {
            'Set-Cookie': `${cookie}=${name}; Path=/; HttpOnly; SameSite=Strict${name ? '' : '; Max-Age=0'}`,
            Location: '/peptide-log',
        }).end()
        if (req.url === '/cdn-cgi/access/logout') return setUser('')
        if (req.method === 'POST' && req.url.startsWith('/__access/')) {
            const user = req.url.slice('/__access/'.length)
            if (!people.has(user) || req.headers.origin !== `http://${host}`) return res.writeHead(403).end()
            return setUser(user)
        }
        const user = (req.headers.cookie ?? '').split(/;\s*/).find(c => c.startsWith(`${cookie}=`))?.split('=')[1]
        if (req.url === '/__access' || !people.has(user)) {
            if (req.method !== 'GET') return res.writeHead(401).end()
            return res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }).end(`<!doctype html>
                <meta name="viewport" content="width=device-width, initial-scale=1"><title>Local Access</title>
                <style>body{margin:10vh auto;max-width:24rem;padding:1rem;font:16px system-ui;color:#183531}button{display:block;width:100%;padding:.75rem;margin:.6rem 0;border:1px solid #bacbc9;background:white;border-radius:6px;text-align:left;font:inherit;cursor:pointer}button:hover{background:#ecfdf5}</style>
                <main><h1>Local ${port === 5391 ? 'Admin' : 'API'}</h1><p>Choose a test identity</p>
                ${[...people].map(([id,email]) => `<form method="post" action="/__access/${id}"><button>${email}</button></form>`).join('')}</main>`)
        }
        const headers = { host, 'cf-access-jwt-assertion': assertion(user, audience) }
        for (const name of ['content-type', 'content-length', 'cookie', 'origin', 'accept']) {
            if (req.headers[name]) headers[name] = req.headers[name]
        }
        const upstream = request({ hostname: '127.0.0.1', port: 5393, path: req.url, method: req.method, headers }, response => {
            res.writeHead(response.statusCode, response.headers)
            response.pipe(res)
        })
        upstream.on('error', () => res.writeHead(503).end('Admin is restarting. Reload to retry.'))
        req.pipe(upstream)
    }).listen(port, '127.0.0.1')
}
